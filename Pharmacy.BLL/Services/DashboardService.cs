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
    private const int MaxListItems = 100;

    private readonly PharmacyDbContext _db;

    public DashboardService(PharmacyDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var userId = actor?.UserId ?? Guid.Empty;

        var roleAllowed = userId != Guid.Empty
            && (actor!.Role == AppRoles.Admin
                || actor.Role == AppRoles.Pharmacist
                || actor.Role == AppRoles.Driver);

        var isActive = roleAllowed
            && await _db.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId && u.IsActive, cancellationToken);

        if (!isActive)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "You are not allowed to view this dashboard.",
                "غير مسموح لك بعرض هذه اللوحة.");
        }

        var isDriver = actor!.Role == AppRoles.Driver;

        // A driver only ever sees orders assigned to them. The owner comes from the verified actor.
        IQueryable<Order> scope = _db.Orders.AsNoTracking();
        if (isDriver)
        {
            scope = scope.Where(o => o.DriverId == userId);
        }

        var orderCount = await scope.CountAsync(cancellationToken);
        var pendingCount = await scope.CountAsync(o => o.Status == OrderStatus.PendingReview, cancellationToken);
        var deliveredCount = await scope.CountAsync(o => o.Status == OrderStatus.Delivered, cancellationToken);
        var completedSales = await scope
            .Where(o => o.Status == OrderStatus.Delivered)
            .SumAsync(o => o.Total ?? 0m, cancellationToken);

        if (isDriver)
        {
            var driverOrders = await scope
                .Include(o => o.OrderItems)
                .Include(o => o.Driver)
                .OrderByDescending(o => o.Id)
                .Take(MaxListItems)
                .ToListAsync(cancellationToken);

            // Drivers never receive prescription images, product requests or the catalog.
            return new DashboardDto(
                Orders: driverOrders.Select(o => ToOrderDto(o, includePrivate: false)).ToList(),
                Products: Array.Empty<ProductDto>(),
                Requests: Array.Empty<ProductRequestDto>(),
                Drivers: Array.Empty<UserDto>(),
                OrderCount: orderCount,
                PendingCount: pendingCount,
                DeliveredCount: deliveredCount,
                CompletedSales: completedSales);
        }

        // Admin and Pharmacist: authorized queues, catalog overview and assignable drivers.
        var staffOrders = await scope
            .Include(o => o.OrderItems)
            .Include(o => o.Driver)
            .Include(o => o.PrescriptionImages)
            .Include(o => o.ProductRequests).ThenInclude(r => r.ProductRequestImages)
            .AsSplitQuery()
            .OrderByDescending(o => o.Id)
            .Take(MaxListItems)
            .ToListAsync(cancellationToken);

        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Categories)
            .Include(p => p.ProductImage)
            .OrderByDescending(p => p.Id)
            .Take(MaxListItems)
            .ToListAsync(cancellationToken);

        var requests = await _db.ProductRequests
            .AsNoTracking()
            .Include(r => r.ProductRequestImages)
            .OrderByDescending(r => r.Id)
            .Take(MaxListItems)
            .ToListAsync(cancellationToken);

        var drivers = await LoadActiveDriversAsync(cancellationToken);

        return new DashboardDto(
            Orders: staffOrders.Select(o => ToOrderDto(o, includePrivate: true)).ToList(),
            Products: products.Select(ToProductDto).ToList(),
            Requests: requests.Select(ToRequestDto).ToList(),
            Drivers: drivers,
            OrderCount: orderCount,
            PendingCount: pendingCount,
            DeliveredCount: deliveredCount,
            CompletedSales: completedSales)
        {
            ProductCount = await _db.Products.CountAsync(cancellationToken),
            ProductsByCategory = await _db.Categories.AsNoTracking()
                .Select(c => new { c.Id, Count = c.Products.Count })
                .ToDictionaryAsync(c => c.Id, c => c.Count, cancellationToken)
        };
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

    // Active users whose only role is Driver. Used by the assignment controls.
    private async Task<IReadOnlyList<UserDto>> LoadActiveDriversAsync(CancellationToken cancellationToken)
    {
        var driverRoleId = await _db.Roles
            .AsNoTracking()
            .Where(r => r.Name == AppRoles.Driver)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (driverRoleId is not { } roleId)
        {
            return Array.Empty<UserDto>();
        }

        var rows = await _db.Users
            .AsNoTracking()
            .Where(u => u.IsActive
                && _db.UserRoles.Count(ur => ur.UserId == u.Id) == 1
                && _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId))
            .OrderBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .ToListAsync(cancellationToken);

        return rows
            .Select(u => new UserDto(
                u.Id,
                u.FirstName,
                u.LastName,
                u.Email ?? string.Empty,
                u.PhoneNumber ?? string.Empty,
                AppRoles.Driver,
                u.IsActive,
                u.PhoneNumberConfirmed))
            .ToList();
    }

    // Storage object keys are never exposed; images are identified by id and a generic display name.
    private static OrderDto ToOrderDto(Order o, bool includePrivate) => new(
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
        includePrivate
            ? o.PrescriptionImages
                .OrderBy(i => i.Id)
                .Select(i => new ImageDto(i.Id, $"Prescription image {i.Id}"))
                .ToList()
            : Array.Empty<ImageDto>(),
        includePrivate
            ? o.ProductRequests.OrderBy(r => r.Id).Select(ToRequestDto).ToList()
            : Array.Empty<ProductRequestDto>());

    private static ProductRequestDto ToRequestDto(ProductRequest r) => new(
        r.Id,
        r.OrderId,
        r.Description,
        r.Status,
        r.ReviewedBy,
        r.ReviewedAt,
        r.ReviewNotes,
        r.CreatedAt,
        r.ProductRequestImages
            .OrderBy(i => i.Id)
            .Select(i => new ImageDto(i.Id, $"Request image {i.Id}"))
            .ToList());

    private static ProductDto ToProductDto(Product p) => new(
        p.Id,
        p.NameAr,
        p.NameEn,
        p.DescriptionAr,
        p.DescriptionEn,
        p.Price,
        p.Categories.Select(c => c.Id).ToList(),
        p.BrandId,
        p.MaxOrderQuantity,
        p.IsActive,
        p.IsAvailable,
        p.ProductImage is null ? null : new ImageDto(p.ProductImage.Id, p.NameEn));
}
