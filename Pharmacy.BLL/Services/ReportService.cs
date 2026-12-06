using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;

namespace Pharmacy.BLL.Services;

public sealed class ReportService : IReportService
{
    private readonly PharmacyDbContext _db;

    public ReportService(PharmacyDbContext db)
    {
        _db = db;
    }

    public Task<SalesReportDto> SalesAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin and validate UTC date range, actual order type and optional driver Guid.
        // TODO 2: Query Orders directly with requested bounds; Aggregate Delivered orders by date with decimal totals; exclude Returned/Cancelled and uncalculated orders.
        // TODO 3: Return typed report data. Do not infer historic transitions from current state; never expose private attachment bytes.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReportService.SalesAsync is not implemented.");
    }

    public Task<DeliveryReportDto> DeliveryAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin and validate UTC date range, actual order type and optional driver Guid.
        // TODO 2: Query Orders directly with requested bounds; Aggregate actual current OutForDelivery/Delivered/Returned/Cancelled counts, optionally scoped to DriverId; no attempt history.
        // TODO 3: Return typed report data. Do not infer historic transitions from current state; never expose private attachment bytes.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReportService.DeliveryAsync is not implemented.");
    }
}
