using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class DashboardService : IDashboardService
{
    private const int MaxDriverOrders = 100;

    private readonly PharmacyDbContext _db;

    public DashboardService(PharmacyDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        if (actor is null || actor.UserId == Guid.Empty)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "A signed-in user is required.",
                "يجب تسجيل الدخول أولاً.");
        }

        if (actor.Role != AppRoles.Driver)
        {
            // Admin and Pharmacist dashboards also need the catalog and product requests,
            // which belong to other modules, so they are not implemented here yet.
            throw new NotImplementedException(
                "DashboardService.GetAsync is implemented for the Driver role only.");
        }

        var isActiveDriver = await _db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == actor.UserId && u.IsActive, cancellationToken);

        if (!isActiveDriver)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "This account is not active.",
                "هذا الحساب غير نشط.");
        }

        // Only orders assigned to this driver. The owner always comes from the verified actor.
        var scope = _db.Orders.AsNoTracking().Where(o => o.DriverId == actor.UserId);

        var orderCount = await scope.CountAsync(cancellationToken);
        var pendingCount = await scope.CountAsync(o => o.Status == OrderStatus.PendingReview, cancellationToken);
        var deliveredCount = await scope.CountAsync(o => o.Status == OrderStatus.Delivered, cancellationToken);
        var completedSales = await scope
            .Where(o => o.Status == OrderStatus.Delivered)
            .SumAsync(o => o.Total ?? 0m, cancellationToken);

        var orders = await scope
            .Include(o => o.OrderItems)
            .Include(o => o.Driver)
            .OrderByDescending(o => o.Id)
            .Take(MaxDriverOrders)
            .ToListAsync(cancellationToken);

        return new DashboardDto(
            Orders: orders.Select(ToDriverOrderDto).ToList(),
            Products: Array.Empty<ProductDto>(),
            Requests: Array.Empty<ProductRequestDto>(),
            Drivers: Array.Empty<UserDto>(),
            OrderCount: orderCount,
            PendingCount: pendingCount,
            DeliveredCount: deliveredCount,
            CompletedSales: completedSales);
    }

    public async Task<AccountOverviewDto> AccountAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var userId = actor?.UserId ?? Guid.Empty;

        var isActiveCustomer = userId != Guid.Empty
            && actor!.Role == AppRoles.Customer
            && await _db.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        if (!isActiveCustomer)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "Only an active customer can view this overview.",
                "هذه الصفحة للعميل النشط فقط.");
        }

        // Counts only, scoped to the signed-in customer. Product requests are owned
        // through their parent order.
        var orders = await _db.Orders
            .AsNoTracking()
            .CountAsync(o => o.CustomerId == userId, cancellationToken);

        var addresses = await _db.Addresses
            .AsNoTracking()
            .CountAsync(a => a.CustomerId == userId, cancellationToken);

        var requests = await _db.ProductRequests
            .AsNoTracking()
            .CountAsync(r => r.Order != null && r.Order.CustomerId == userId, cancellationToken);

        return new AccountOverviewDto(orders, addresses, requests);
    }

    // Drivers never receive prescription images or product requests, so those lists stay empty.
    private static OrderDto ToDriverOrderDto(Order o) => new(
        o.Id,
        o.CustomerId,
        o.DriverId,
        o.Driver is null ? null : $"{o.Driver.FirstName} {o.Driver.LastName}".Trim(),
        o.OrderType,
        o.Status,
        o.UnavailablePolicy,
        new ShippingAddressDto(
            o.ZoneId, o.ShippingZoneAr, o.ShippingZoneEn, o.ShippingName, o.ShippingPhone,
            o.ShippingGovernorate, o.ShippingCity, o.ShippingDistrict, o.ShippingStreet,
            o.ShippingBuildingNumber, o.ShippingFloor, o.ShippingApartment, o.ShippingLandmark,
            o.ShippingDirections, o.Latitude, o.Longitude),
        o.OrderItems
            .OrderBy(i => i.Id)
            .Select(i => new OrderItemDto(
                i.Id, i.ProductId, i.NameAr, i.NameEn, i.Quantity, i.UnitPrice, i.LineTotal, i.ReplacementReason))
            .ToList(),
        o.Subtotal,
        o.CouponDiscount,
        o.DeliveryFee,
        o.Total,
        o.CouponId,
        o.CouponCodeSnapshot,
        o.CancellationReason,
        o.ReviewedBy,
        o.ReviewedAt,
        o.ConfirmedAt,
        o.CreatedAt,
        o.UpdatedAt,
        Array.Empty<ImageDto>(),
        Array.Empty<ProductRequestDto>());
}