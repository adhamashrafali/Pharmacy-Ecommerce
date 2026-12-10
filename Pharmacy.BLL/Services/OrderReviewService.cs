using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class OrderReviewService(
    PharmacyDbContext db, UserManager<ApplicationUser> users, IOrderService orders, ICouponService coupons, IReferenceDataService referenceData) : IOrderReviewService
{
    private static readonly string[] StaffRoles = [AppRoles.Admin, AppRoles.Pharmacist];

    public async Task<OrderEditorDto> GetAsync(ActorDto actor, long orderId, CancellationToken cancellationToken = default)
    {
        await OrderService.RequireAsync(users, actor, StaffRoles, cancellationToken);
        var order = await orders.GetAsync(actor, orderId, cancellationToken);
        if (order.Status != OrderStatus.PendingReview) throw OrderService.Locked();
        var currentIds = order.Items.Select(i => i.ProductId).ToArray();
        var catalog = await ProjectProducts(db.Products.AsNoTracking()
            .Where(p => p.IsActive || currentIds.Contains(p.Id))
            .OrderBy(p => p.NameEn).ThenBy(p => p.Id)).ToListAsync(cancellationToken);
        var references = await referenceData.GetAsync(actor, cancellationToken: cancellationToken);
        return new OrderEditorDto(order, catalog, references.Zones, references);
    }

    public async Task<ReviewQuoteDto> QuoteAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default)
    {
        await OrderService.RequireAsync(users, actor, StaffRoles, cancellationToken);
        var order = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.OrderItems).Include(o => o.PrescriptionImages)
            .SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken) ?? throw OrderService.Missing();
        if (order.Status != OrderStatus.PendingReview) throw OrderService.Locked();
        var (quote, _) = await CalculateAsync(order, input, cancellationToken);
        return quote;
    }

    public Task<OrderDto> SaveAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default) =>
        PersistAsync(actor, orderId, input, approve: false, cancellationToken);

    public Task<OrderDto> ApproveAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default) =>
        PersistAsync(actor, orderId, input, approve: true, cancellationToken);

    private async Task<OrderDto> PersistAsync(ActorDto actor, long orderId, ReviewOrderDto input, bool approve, CancellationToken ct)
    {
        await OrderService.RequireAsync(users, actor, StaffRoles, ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var order = await OrderService.LockForChangeAsync(db, db.Orders.Where(o => o.Id == orderId), pendingOnly: true, ct);
            var (quote, zone) = await CalculateAsync(order, input, ct);
            if (quote.Errors.Count != 0) throw OrderService.Invalid(string.Join(" ", quote.Errors));
            if (quote.CancelRequired)
                await OrderService.CancelOrderAsync(db, coupons, order, "Cancelled under the unavailable-product policy.", actor.UserId, ct);
            else
            {
                if (approve && quote.Lines.Count == 0) throw OrderService.Invalid("Cannot approve an empty order.");

                var current = order.OrderItems.ToDictionary(i => i.ProductId);
                var kept = quote.Lines.Select(l => l.Product.Id).ToHashSet();
                db.OrderItems.RemoveRange(current.Values.Where(i => !kept.Contains(i.ProductId)));
                foreach (var line in quote.Lines)
                {
                    if (!current.TryGetValue(line.Product.Id, out var item))
                    {
                        item = new OrderItem { ProductId = line.Product.Id, OrderId = order.Id };
                        db.OrderItems.Add(item);
                    }
                    item.NameAr = line.Product.NameAr;
                    item.NameEn = line.Product.NameEn;
                    item.Quantity = line.Quantity;
                    item.UnitPrice = line.Product.Price;
                    item.ReplacementReason = line.ReplacementReason;
                }
                order.ZoneId = zone!.Id;
                order.ShippingZoneAr = zone.NameAr;
                order.ShippingZoneEn = zone.NameEn;
                order.Subtotal = quote.Subtotal;
                order.CouponDiscount = quote.CouponDiscount;
                order.DeliveryFee = quote.DeliveryFee;
                order.UpdatedAt = DateTime.UtcNow;
                if (approve)
                {
                    order.Status = OrderStatus.Preparing;
                    order.ReviewedBy = actor.UserId;
                    order.ReviewedAt = order.UpdatedAt;
                    order.ConfirmedAt = order.UpdatedAt;
                }

                foreach (var request in order.ProductRequests.Where(r => r.Status == ProductRequestStatus.Pending))
                {
                    request.ReviewNotes = input.RequestReviewNotes?.Trim();
                    if (approve)
                    {
                        request.Status = ProductRequestStatus.Approved;
                        request.ReviewedBy = actor.UserId;
                        request.ReviewedAt = order.ReviewedAt;
                    }
                }

                if (input.RemoveCoupon)
                {
                    order.CouponId = null;
                    order.CouponCodeSnapshot = null;
                    await coupons.ReleaseCouponAsync(order.Id, ct);
                }
                else if (!string.IsNullOrWhiteSpace(order.CouponCodeSnapshot))
                {
                    var reserved = await coupons.ReserveCouponAsync(CustomerActor(order), order.CouponCodeSnapshot, quote.Subtotal, order.Id, ct);
                    order.CouponId = reserved.CouponId;
                    order.CouponCodeSnapshot = reserved.Code;
                    order.CouponDiscount = reserved.Discount;
                }
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
        }
        return await orders.GetAsync(actor, orderId, ct);
    }

    public async Task RejectAsync(ActorDto actor, long orderId, string reason, CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        await OrderService.RequireAsync(users, actor, StaffRoles, ct);
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw OrderService.Invalid("Enter a rejection reason of up to 1000 characters.", "Reason");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var order = await OrderService.LockForChangeAsync(db, db.Orders.Where(o => o.Id == orderId), pendingOnly: true, ct);
        await OrderService.CancelOrderAsync(db, coupons, order, reason.Trim(), actor.UserId, ct);
        await transaction.CommitAsync(ct);
    }

    private async Task<(ReviewQuoteDto Quote, DeliveryZone? Zone)> CalculateAsync(Order order, ReviewOrderDto input, CancellationToken ct)
    {
        if (input.Lines is null || input.Lines.Count > 50 || input.RequestReviewNotes?.Length > 1000)
            throw OrderService.Invalid("Check the number of lines and the length of the review notes.");

        var originals = order.OrderItems.ToDictionary(i => i.ProductId);
        var ids = originals.Keys.Concat(input.Lines.Select(l => l.ProductId)).Distinct().ToArray();
        var products = await ProjectProducts(db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))).ToDictionaryAsync(p => p.Id, ct);
        bool Available(long id) => products.TryGetValue(id, out var product) && product.IsActive && product.IsAvailable;
        if (order.UnavailablePolicy == UnavailablePolicy.Cancel && originals.Keys.Any(id => !Available(id)))
            return (new ReviewQuoteDto([], 0, 0, 0, 0, true, []), null);

        var zone = await db.DeliveryZones.AsNoTracking().SingleOrDefaultAsync(z => z.Id == input.ZoneId && z.IsActive, ct);
        var errors = new List<string>();
        if (zone is null) errors.Add("Choose an active delivery zone.");
        if (order.OrderType == OrderType.Prescription && order.PrescriptionImages.Count == 0)
            errors.Add("Prescription images are required for this order.");

        var candidates = new List<ReviewLineDto>();
        foreach (var line in input.Lines)
        {
            if (line.Quantity < 0 || line.ProductId < 0 || line.ReplacementReason?.Length > 1000)
            {
                errors.Add("Check line quantities and replacement reasons.");
                continue;
            }

            var reason = line.ReplacementReason?.Trim();
            if (line.OriginalProductId is long source)
            {
                if (!originals.TryGetValue(source, out var original))
                {
                    errors.Add("Invalid source order line.");
                    continue;
                }
                if (!Available(source))
                {
                    if (order.UnavailablePolicy == UnavailablePolicy.Remove || line.ProductId == source)
                        continue;
                    if (line.Quantity > 0 && line.ProductId > 0 && string.IsNullOrEmpty(reason))
                    {
                        errors.Add("Explain the selected replacement.");
                        continue;
                    }
                }
                if (source == line.ProductId && string.IsNullOrEmpty(reason)) reason = original.ReplacementReason;
            }
            if (line.Quantity == 0 || line.ProductId == 0) continue;
            if (!Available(line.ProductId))
            {
                errors.Add("Select an active, available product.");
                continue;
            }

            var product = products[line.ProductId];
            candidates.Add(new ReviewLineDto(product, line.Quantity, product.Price * line.Quantity, reason));
        }

        var lines = new List<ReviewLineDto>();
        foreach (var group in candidates.GroupBy(l => l.Product.Id))
        {
            var product = group.First().Product;
            var quantity = group.Sum(l => (long)l.Quantity);
            var reason = string.Join("; ", group.Select(l => l.ReplacementReason).Where(r => !string.IsNullOrWhiteSpace(r)).Distinct());
            if (quantity > int.MaxValue || quantity > product.MaxOrderQuantity)
            {
                errors.Add($"The quantity exceeds the limit for {product.NameEn}.");
                continue;
            }
            if (reason.Length > 1000) errors.Add("Combined replacement reasons must be at most 1000 characters.");
            if (!input.CustomerConsentConfirmed && quantity > (originals.GetValueOrDefault(product.Id)?.Quantity ?? 0))
                errors.Add("Confirm customer consent for added products or quantities.");
            lines.Add(new ReviewLineDto(product, (int)quantity, product.Price * quantity, reason.Length == 0 ? null : reason));
        }

        var subtotal = OrderService.ValidateSubtotal(lines.Sum(l => l.LineTotal));
        var fee = zone?.Fee ?? 0;
        decimal discount = 0;
        if (!input.RemoveCoupon && !string.IsNullOrWhiteSpace(order.CouponCodeSnapshot) && errors.Count == 0)
        {
            try
            {
                discount = (await coupons.QuoteAsync(CustomerActor(order), order.CouponCodeSnapshot, subtotal, order.Id, ct)).Discount;
            }
            catch (BusinessException ex)
            {
                errors.Add(ex.Message + " You may remove the coupon explicitly.");
            }
        }

        return (new ReviewQuoteDto(lines, subtotal, discount, fee, subtotal - discount + fee, false, errors), zone);
    }

    private static IQueryable<ProductDto> ProjectProducts(IQueryable<Product> products) => products.Select(p =>
        new ProductDto(p.Id, p.NameAr, p.NameEn, p.DescriptionAr, p.DescriptionEn, p.Price,
            p.Categories.Select(c => c.Id).ToList(), p.BrandId, p.MaxOrderQuantity, p.IsActive, p.IsAvailable, null));

    private static ActorDto CustomerActor(Order order) => new(order.CustomerId, AppRoles.Customer);
}
