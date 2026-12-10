using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class DeliveryService : IDeliveryService
{
    private readonly PharmacyDbContext _db;

    public DeliveryService(PharmacyDbContext db)
    {
        _db = db;
    }

    public async Task<OrderDto> AssignAsync(ActorDto actor, long orderId, Guid driverId, CancellationToken cancellationToken = default)
    {
        await RequireActiveActorAsync(actor, allowDriver: false, cancellationToken);

        if (orderId <= 0)
        {
            throw new BusinessException(
                BusinessError.Validation, "Order id is not valid.", "رقم الطلب غير صالح.", nameof(orderId));
        }

        if (driverId == Guid.Empty)
        {
            throw new BusinessException(
                BusinessError.Validation, "Driver id is not valid.", "معرّف السائق غير صالح.", nameof(driverId));
        }

        var driverIsActive = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == driverId && u.IsActive, cancellationToken);

        var driverRoles = await (
            from ur in _db.UserRoles
            join r in _db.Roles on ur.RoleId equals r.Id
            where ur.UserId == driverId
            select r.Name).ToListAsync(cancellationToken);

        if (!driverIsActive || driverRoles.Count != 1 || driverRoles[0] != AppRoles.Driver)
        {
            throw new BusinessException(
                BusinessError.RuleViolation,
                "The selected user is not an active driver.",
                "المستخدم المختار ليس سائقاً نشطاً.",
                nameof(driverId));
        }

        // One atomic UPDATE: the order is changed only if it is still Preparing and unassigned,
        // and DriverId and Status change together.
        var now = DateTime.UtcNow;
        var assignedDriver = (Guid?)driverId;
        var affected = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Preparing && o.DriverId == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(o => o.DriverId, assignedDriver)
                      .SetProperty(o => o.Status, OrderStatus.OutForDelivery)
                      .SetProperty(o => o.UpdatedAt, now),
                cancellationToken);

        if (affected == 0)
        {
            var exists = await _db.Orders.AsNoTracking().AnyAsync(o => o.Id == orderId, cancellationToken);
            if (!exists)
            {
                throw new BusinessException(
                    BusinessError.NotFound, "Order was not found.", "الطلب غير موجود.");
            }

            throw new BusinessException(
                BusinessError.InvalidState,
                "Only an unassigned order in Preparing can be assigned to a driver.",
                "لا يمكن إسناد إلا طلب قيد التجهيز وليس له سائق.");
        }

        return await LoadOrderDtoAsync(orderId, cancellationToken);
    }

    public async Task<OrderDto> CompleteAsync(ActorDto actor, long orderId, CompleteDeliveryDto input, CancellationToken cancellationToken = default)
    {
        await RequireActiveActorAsync(actor, allowDriver: true, cancellationToken);

        if (orderId <= 0)
        {
            throw new BusinessException(
                BusinessError.Validation, "Order id is not valid.", "رقم الطلب غير صالح.", nameof(orderId));
        }

        if (input is null || !input.Confirmed)
        {
            throw new BusinessException(
                BusinessError.Validation,
                "Confirmation is required.",
                "التأكيد مطلوب.",
                nameof(input.Confirmed));
        }

        if (input.Outcome != OrderStatus.Delivered && input.Outcome != OrderStatus.Returned)
        {
            throw new BusinessException(
                BusinessError.Validation,
                "Outcome must be Delivered or Returned.",
                "النتيجة يجب أن تكون تم التسليم أو مرتجع.",
                nameof(input.Outcome));
        }

        var outcome = input.Outcome;
        var couponState = outcome == OrderStatus.Delivered ? "Used" : "Released";
        var now = DateTime.UtcNow;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // Only an OutForDelivery order can complete. A driver can only complete an order
        // assigned to them, and that ownership check is part of the query itself.
        IQueryable<Order> candidate = _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.OutForDelivery);

        if (actor.Role == AppRoles.Driver)
        {
            candidate = candidate.Where(o => o.DriverId == actor.UserId);
        }

        var affected = await candidate.ExecuteUpdateAsync(
            s => s.SetProperty(o => o.Status, outcome)
                  .SetProperty(o => o.UpdatedAt, now),
            cancellationToken);

        if (affected == 0)
        {
            var info = await _db.Orders
                .AsNoTracking()
                .Where(o => o.Id == orderId)
                .Select(o => new { o.DriverId })
                .FirstOrDefaultAsync(cancellationToken);

            // A driver is told "not found" for orders that are not theirs.
            if (info is null || (actor.Role == AppRoles.Driver && info.DriverId != actor.UserId))
            {
                throw new BusinessException(
                    BusinessError.NotFound, "Order was not found.", "الطلب غير موجود.");
            }

            throw new BusinessException(
                BusinessError.InvalidState,
                "Only an order that is out for delivery can be completed.",
                "لا يمكن إنهاء إلا طلب في الطريق.");
        }

        // Coupon usage becomes Used on delivery or Released on return.
        await _db.CouponUsages
            .Where(u => u.OrderId == orderId && u.State == "Reserved")
            .ExecuteUpdateAsync(
                s => s.SetProperty(u => u.State, couponState)
                      .SetProperty(u => u.UpdatedAt, now),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return await LoadOrderDtoAsync(orderId, cancellationToken);
    }

    private async Task RequireActiveActorAsync(ActorDto actor, bool allowDriver, CancellationToken cancellationToken)
    {
        var roleAllowed = actor is not null
            && actor.UserId != Guid.Empty
            && (actor.Role == AppRoles.Admin
                || actor.Role == AppRoles.Pharmacist
                || (allowDriver && actor.Role == AppRoles.Driver));

        var isActive = roleAllowed
            && await _db.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == actor!.UserId && u.IsActive, cancellationToken);

        if (!isActive)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "You are not allowed to perform this action.",
                "غير مسموح لك بتنفيذ هذا الإجراء.");
        }
    }

    private async Task<OrderDto> LoadOrderDtoAsync(long orderId, CancellationToken cancellationToken)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.OrderItems)
            .Include(o => o.Driver)
            .FirstAsync(o => o.Id == orderId, cancellationToken);

        // Prescription images and product requests are left empty here; the shared
        // order mapper that fills them is not part of this service.
        return new OrderDto(
            order.Id,
            order.CustomerId,
            order.DriverId,
            order.Driver is null ? null : $"{order.Driver.FirstName} {order.Driver.LastName}".Trim(),
            order.OrderType,
            order.Status,
            order.UnavailablePolicy,
            new ShippingAddressDto(
                order.ZoneId, order.ShippingZoneAr, order.ShippingZoneEn, order.ShippingName, order.ShippingPhone,
                order.ShippingGovernorate, order.ShippingCity, order.ShippingDistrict, order.ShippingStreet,
                order.ShippingBuildingNumber, order.ShippingFloor, order.ShippingApartment, order.ShippingLandmark,
                order.ShippingDirections, order.Latitude, order.Longitude),
            order.OrderItems
                .OrderBy(i => i.Id)
                .Select(i => new OrderItemDto(
                    i.Id, i.ProductId, i.NameAr, i.NameEn, i.Quantity, i.UnitPrice, i.LineTotal, i.ReplacementReason))
                .ToList(),
            order.Subtotal,
            order.CouponDiscount,
            order.DeliveryFee,
            order.Total,
            order.CouponId,
            order.CouponCodeSnapshot,
            order.CancellationReason,
            order.ReviewedBy,
            order.ReviewedAt,
            order.ConfirmedAt,
            order.CreatedAt,
            order.UpdatedAt,
            Array.Empty<ImageDto>(),
            Array.Empty<ProductRequestDto>());
    }
}