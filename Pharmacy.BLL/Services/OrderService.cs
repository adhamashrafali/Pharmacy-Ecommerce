using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pharmacy.BLL.Configuration;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class OrderService(
    PharmacyDbContext db, UserManager<ApplicationUser> users, ImageService images,
    ICouponService coupons, IOptions<IdentityPolicyOptions> policy) : IOrderService
{
    public async Task<OrderDto> SubmitAsync(ActorDto actor, SubmitOrderDto input, CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        var customer = await RequireAsync(users, actor, [AppRoles.Customer], ct);
        if (policy.Value.RequireVerifiedPhoneForOrders && !customer.PhoneNumberConfirmed)
            throw Invalid("Verify your phone number before placing an order.", "ShippingPhone");

        var name = input.ShippingName?.Trim();
        var phone = input.ShippingPhone?.Trim();
        var code = input.CouponCode?.Trim();
        var description = input.Description?.Trim();
        if (input.CheckoutKey == Guid.Empty || !Enum.IsDefined(input.OrderType) || !Enum.IsDefined(input.UnavailablePolicy))
            throw Invalid("Invalid checkout details.");
        if (string.IsNullOrEmpty(name) || name.Length > 200) throw Invalid("Enter a shipping name.", "ShippingName");
        if (string.IsNullOrEmpty(phone) || phone.Length > 16 || !phone.TrimStart('+').Any() ||
            phone.TrimStart('+').Any(c => c is < '0' or > '9') || phone.StartsWith("++", StringComparison.Ordinal))
            throw Invalid("Enter a valid shipping phone.", "ShippingPhone");
        if (code?.Length > 50) throw Invalid("The coupon code is too long.", "Coupon");
        if (input.Images is null || input.Images.Count > 5 ||
            input.OrderType == OrderType.Prescription && input.Images.Count == 0 ||
            input.OrderType == OrderType.Normal && input.Images.Count > 0)
            throw Invalid("Check the number of attached images.", "Images");
        if (input.OrderType == OrderType.Manual && (description?.Length > 1000 ||
            string.IsNullOrEmpty(description) && input.Images.Count == 0))
            throw Invalid("Enter a description or attach a product image.", "Description");

        var keys = new List<string>();
        long orderId;
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var existing = await db.Orders.Where(o => o.CustomerId == customer.Id && o.CheckoutKey == input.CheckoutKey)
                .Select(o => new { o.Id, o.OrderType }).SingleOrDefaultAsync(ct);
            if (existing is not null)
            {
                if (existing.OrderType != input.OrderType) throw Invalid("This checkout key has already been used.");
                orderId = existing.Id;
            }
            else
            {
                var address = await db.Addresses.AsNoTracking().Include(a => a.Zone)
                    .SingleOrDefaultAsync(a => a.Id == input.AddressId && a.CustomerId == customer.Id, ct);
                if (address is null || !address.Zone.IsActive || address.Latitude is < -90 or > 90 ||
                    address.Longitude is < -180 or > 180)
                    throw Invalid("Select a saved address in an active delivery zone.", "AddressId");

                var now = DateTime.UtcNow;
                var order = new Order
                {
                    CustomerId = customer.Id, CheckoutKey = input.CheckoutKey, OrderType = input.OrderType,
                    Status = OrderStatus.PendingReview, UnavailablePolicy = input.UnavailablePolicy,
                    ZoneId = address.ZoneId, ShippingZoneAr = address.Zone.NameAr, ShippingZoneEn = address.Zone.NameEn,
                    ShippingName = name, ShippingPhone = phone, ShippingGovernorate = address.Governorate,
                    ShippingCity = address.City, ShippingDistrict = address.District, ShippingStreet = address.Street,
                    ShippingBuildingNumber = address.BuildingNumber, ShippingFloor = address.Floor, ShippingApartment = address.Apartment,
                    ShippingLandmark = address.Landmark, ShippingDirections = address.Directions,
                    Latitude = address.Latitude, Longitude = address.Longitude, CreatedAt = now, UpdatedAt = now
                };

                var committing = false;
                try
                {
                    if (input.OrderType == OrderType.Normal)
                        await PrepareCartAsync(order, address.Zone, ct);
                    else
                    {
                        if (input.OrderType == OrderType.Manual)
                            order.ProductRequests.Add(new ProductRequest
                            {
                                CustomerId = customer.Id,
                                Description = string.IsNullOrEmpty(description) ? "Image-only product request / طلب منتج بالصور" : description,
                                Status = ProductRequestStatus.Pending, CreatedAt = now
                            });
                        await images.StageOrderImagesAsync(order, input.Images, keys, ct);
                    }

                    db.Orders.Add(order);
                    if (!string.IsNullOrEmpty(code) && input.OrderType != OrderType.Normal)
                    {
                        var normalized = code.ToUpperInvariant();
                        var coupon = await db.Coupons.AsNoTracking().SingleOrDefaultAsync(c => c.NormalizedCode == normalized &&
                            c.IsActive && (c.StartsAt == null || c.StartsAt <= now) && (c.EndsAt == null || c.EndsAt >= now), ct);
                        if (coupon is null) throw Invalid("Coupon is invalid or expired.", "Coupon");
                        order.CouponId = coupon.Id;
                        order.CouponCodeSnapshot = coupon.Code;
                    }
                    await db.SaveChangesAsync(ct);
                    if (!string.IsNullOrEmpty(code) && order.Subtotal is decimal subtotal)
                    {
                        var quote = await coupons.ReserveCouponAsync(actor, code, subtotal, order.Id, ct);
                        order.CouponId = quote.CouponId;
                        order.CouponCodeSnapshot = quote.Code;
                        order.CouponDiscount = quote.Discount;
                        await db.SaveChangesAsync(ct);
                    }
                    committing = true;
                    await transaction.CommitAsync(ct);
                    orderId = order.Id;
                }
                catch when (!committing)
                {
                    await images.DeleteUncommittedOrderImagesAsync(keys);
                    throw;
                }
            }
        }

        return await GetAsync(actor, orderId, ct);
    }

    private async Task PrepareCartAsync(Order order, DeliveryZone zone, CancellationToken ct)
    {
        var cart = await db.Carts.Include(c => c.CartItems).ThenInclude(i => i.Product)
            .SingleOrDefaultAsync(c => c.CustomerId == order.CustomerId, ct);
        if (cart is null || cart.CartItems.Count == 0) throw Invalid("The cart is empty.");
        foreach (var row in cart.CartItems)
        {
            if (!row.Product.IsActive || !row.Product.IsAvailable || row.Quantity <= 0 ||
                row.Quantity > row.Product.MaxOrderQuantity)
                throw Invalid("Check product availability and maximum quantities in your cart.");

            order.OrderItems.Add(new OrderItem
            {
                ProductId = row.ProductId, NameAr = row.Product.NameAr, NameEn = row.Product.NameEn,
                Quantity = row.Quantity, UnitPrice = row.Product.Price
            });
        }
        order.Subtotal = ValidateSubtotal(order.OrderItems.Sum(i => i.UnitPrice * i.Quantity));
        order.CouponDiscount = 0;
        order.DeliveryFee = zone.Fee;
        db.CartItems.RemoveRange(cart.CartItems);
        cart.UpdatedAt = order.UpdatedAt;
    }

    public async Task<PageDto<OrderDto>> SearchAsync(ActorDto actor, OrderFilterDto filter, CancellationToken cancellationToken = default)
    {
        await RequireAsync(users, actor, ReadRoles, cancellationToken);
        if (filter.Page < 1 || filter.PageSize is < 1 or > 100 || (long)(filter.Page - 1) * filter.PageSize > int.MaxValue ||
            filter.Status is { } status && !Enum.IsDefined(status) || filter.Type is { } type && !Enum.IsDefined(type) ||
            filter.Search?.Length > 200)
            throw Invalid("Invalid order filters.");

        var query = Scoped(actor);
        if (filter.Status is { } orderStatus) query = query.Where(o => o.Status == orderStatus);
        if (filter.Type is { } orderType) query = query.Where(o => o.OrderType == orderType);
        if (filter.CustomerId is { } customerId) query = query.Where(o => o.CustomerId == customerId);
        if (filter.DriverId is { } driverId) query = query.Where(o => o.DriverId == driverId);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = long.TryParse(search, out var id)
                ? query.Where(o => o.Id == id || o.ShippingPhone.Contains(search))
                : query.Where(o => o.ShippingName.Contains(search) || o.ShippingPhone.Contains(search));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await WithDetails(query, actor).OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToListAsync(cancellationToken);
        return new PageDto<OrderDto>(rows.Select(IdentityMappings.ToOrderDto).ToList(), total, filter.Page, filter.PageSize);
    }

    public async Task<OrderDto> GetAsync(ActorDto actor, long id, CancellationToken cancellationToken = default)
    {
        await RequireAsync(users, actor, ReadRoles, cancellationToken);
        if (id <= 0) throw Missing();
        var order = await WithDetails(Scoped(actor), actor).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        return order is null ? throw Missing() : IdentityMappings.ToOrderDto(order);
    }

    public async Task CancelAsync(ActorDto actor, long id, string? reason, CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        await RequireAsync(users, actor, [AppRoles.Admin, AppRoles.Customer], ct);
        reason = reason?.Trim();
        if (reason?.Length > 1000 || actor.Role == AppRoles.Admin && string.IsNullOrEmpty(reason))
            throw Invalid("Enter a cancellation reason of up to 1000 characters.", "Reason");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var order = await LockForChangeAsync(db, Scoped(actor).Where(o => o.Id == id),
            pendingOnly: actor.Role == AppRoles.Customer, ct);
        await CancelOrderAsync(db, coupons, order, reason, null, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<ProductRequestDto>> RequestsAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        await RequireAsync(users, actor, [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
        var query = db.ProductRequests.AsNoTracking().Include(r => r.ProductRequestImages).AsQueryable();
        if (actor.Role == AppRoles.Customer)
            query = query.Where(r => r.OrderId != null ? r.Order!.CustomerId == actor.UserId : r.CustomerId == actor.UserId);
        var rows = await query.OrderByDescending(r => r.Id).ToListAsync(cancellationToken);
        return rows.Select(IdentityMappings.ToRequestDto).ToList();
    }

    private static readonly string[] ReadRoles = [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver];

    private IQueryable<Order> Scoped(ActorDto actor) => actor.Role switch
    {
        AppRoles.Customer => db.Orders.Where(o => o.CustomerId == actor.UserId),
        AppRoles.Driver => db.Orders.Where(o => o.DriverId == actor.UserId),
        _ => db.Orders
    };

    private static IQueryable<Order> WithDetails(IQueryable<Order> query, ActorDto actor)
    {
        query = query.AsNoTracking().AsSplitQuery().Include(o => o.Driver).Include(o => o.OrderItems);
        return actor.Role == AppRoles.Driver ? query :
            query.Include(o => o.PrescriptionImages).Include(o => o.ProductRequests).ThenInclude(r => r.ProductRequestImages);
    }

    internal static async Task<ApplicationUser> RequireAsync(UserManager<ApplicationUser> users, ActorDto actor, string[] roles, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || !roles.Contains(actor.Role)) throw Forbidden();
        var user = await users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var actual = await users.GetRolesAsync(user);
        if (actual.Count != 1 || actual[0] != actor.Role) throw Forbidden();
        return user;
    }

    internal static async Task<Order> LockForChangeAsync(PharmacyDbContext db, IQueryable<Order> query, bool pendingOnly, CancellationToken ct)
    {
        var eligible = pendingOnly ? query.Where(o => o.Status == OrderStatus.PendingReview) :
            query.Where(o => o.Status == OrderStatus.PendingReview || o.Status == OrderStatus.Preparing || o.Status == OrderStatus.OutForDelivery);
        var now = DateTime.UtcNow;
        var changed = await eligible.ExecuteUpdateAsync(s => s.SetProperty(o => o.UpdatedAt, now), ct);
        if (changed == 0)
        {
            if (!await query.AnyAsync(ct)) throw Missing();
            throw Locked();
        }
        return await query.AsSplitQuery().Include(o => o.OrderItems).Include(o => o.PrescriptionImages)
            .Include(o => o.ProductRequests).SingleAsync(ct);
    }

    internal static async Task CancelOrderAsync(PharmacyDbContext db, ICouponService coupons, Order order,
        string? reason, Guid? reviewer, CancellationToken ct)
    {
        order.Status = OrderStatus.Cancelled;
        order.CancellationReason = reason;
        order.UpdatedAt = DateTime.UtcNow;
        if (reviewer.HasValue)
        {
            order.ReviewedBy = reviewer;
            order.ReviewedAt = order.UpdatedAt;
        }
        foreach (var request in order.ProductRequests.Where(r => r.Status == ProductRequestStatus.Pending))
        {
            request.Status = ProductRequestStatus.Rejected;
            request.ReviewNotes = reason;
            if (reviewer.HasValue)
            {
                request.ReviewedBy = reviewer;
                request.ReviewedAt = order.UpdatedAt;
            }
        }
        await coupons.ReleaseCouponAsync(order.Id, ct);
        await db.SaveChangesAsync(ct);
    }

    internal static decimal ValidateSubtotal(decimal subtotal)
    {
        // Orders.Subtotal is decimal(18, 2).
        if (subtotal is < 0 or > 9_999_999_999_999_999.99m)
            throw Invalid("The subtotal exceeds the supported order amount.");
        return subtotal;
    }

    internal static BusinessException Invalid(string message, string? field = null) =>
        new(BusinessError.Validation, message, "تحقق من بيانات الطلب.", field);
    internal static BusinessException Missing() => new(BusinessError.NotFound, "Order not found.", "الطلب غير موجود.");
    internal static BusinessException Locked() => new(BusinessError.InvalidState, "The order cannot be changed in its current status.", "لا يمكن تعديل الطلب في حالته الحالية.");
    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
}
