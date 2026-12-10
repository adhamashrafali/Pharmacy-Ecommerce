using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class ReportService : IReportService
{
    private readonly PharmacyDbContext _db;

    public ReportService(PharmacyDbContext db)
    {
        _db = db;
    }

    public async Task<SalesReportDto> SalesAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);
        ValidateFilter(filter);

        var periods = await FilteredOrders(filter)
            .Where(o => o.Status == OrderStatus.Delivered && o.Total != null)
            .GroupBy(o => o.UpdatedAt.Date)
            .Select(g => new
            {
                Date = g.Key,
                Count = g.Count(),
                Total = g.Sum(o => o.Total ?? 0m)
            })
            .OrderBy(p => p.Date)
            .ToListAsync(cancellationToken);

        var items = periods
            .Select(p => new SalesPeriodDto(
                DateTime.SpecifyKind(p.Date, DateTimeKind.Utc),
                p.Count,
                p.Total))
            .ToList();

        return new SalesReportDto(
            DeliveredOrders: items.Sum(p => p.DeliveredOrders),
            CompletedSales: items.Sum(p => p.Total),
            Periods: items);
    }

    public async Task<DeliveryReportDto> DeliveryAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);
        ValidateFilter(filter);

        var counts = await FilteredOrders(filter)
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(OrderStatus status) =>
            counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0;

        return new DeliveryReportDto(
            OutForDelivery: CountOf(OrderStatus.OutForDelivery),
            Delivered: CountOf(OrderStatus.Delivered),
            Returned: CountOf(OrderStatus.Returned),
            Cancelled: CountOf(OrderStatus.Cancelled));
    }

    private IQueryable<Order> FilteredOrders(ReportFilterDto filter)
    {
        IQueryable<Order> query = _db.Orders.AsNoTracking();

        if (filter.FromUtc is { } fromUtc)
            query = query.Where(o => o.UpdatedAt >= fromUtc);
        if (filter.ToUtc is { } toUtc)
            query = query.Where(o => o.UpdatedAt <= toUtc);
        if (filter.OrderType is { } orderType)
            query = query.Where(o => o.OrderType == orderType);
        if (filter.DriverId is { } driverId)
            query = query.Where(o => o.DriverId == driverId);

        return query;
    }

    private static void RequireAdmin(ActorDto actor)
    {
        if (actor is null || actor.UserId == Guid.Empty || actor.Role != AppRoles.Admin)
        {
            throw new BusinessException(
                BusinessError.Forbidden,
                "Only an administrator can view reports.",
                "التقارير متاحة للمدير فقط.");
        }
    }

    private static void ValidateFilter(ReportFilterDto filter)
    {
        if (filter is null)
        {
            throw new BusinessException(
                BusinessError.Validation,
                "Report filter is required.",
                "مرشح التقرير مطلوب.");
        }

        if (filter.FromUtc is { } from && filter.ToUtc is { } to && from > to)
        {
            throw new BusinessException(
                BusinessError.Validation,
                "The start date must not be after the end date.",
                "تاريخ البداية يجب ألا يكون بعد تاريخ النهاية.",
                nameof(filter.FromUtc));
        }

        if (filter.OrderType is { } orderType && !Enum.IsDefined(orderType))
        {
            throw new BusinessException(
                BusinessError.Validation,
                "Unknown order type.",
                "نوع الطلب غير معروف.",
                nameof(filter.OrderType));
        }

        if (filter.DriverId is { } driverId && driverId == Guid.Empty)
        {
            throw new BusinessException(
                BusinessError.Validation,
                "Driver id is not valid.",
                "معرّف السائق غير صالح.",
                nameof(filter.DriverId));
        }
    }
}