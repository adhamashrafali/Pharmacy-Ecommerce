using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;

namespace Pharmacy.BLL.Services;

public sealed class DashboardService : IDashboardService
{
    private readonly PharmacyDbContext _db;

    public DashboardService(PharmacyDbContext db)
    {
        _db = db;
    }

    public Task<DashboardDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require active Admin/Pharmacist/Driver; derive role from verified actor, never posted role.
        // TODO 2: Query Orders directly; Driver scopes to DriverId and receives no private prescription/request data. Staff receive authorized queues and catalog overview.
        // TODO 3: Compute order/pending/delivered counts and Delivered-only completed sales. Obtain eligible active drivers for staff assignment controls.
        // TODO 4: Return dashboard projection with actual current state, amounts and driver names; no SQL views/history or fake values.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("DashboardService.GetAsync is not implemented.");
    }

    public Task<AccountOverviewDto> AccountAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require active Customer.
        // TODO 2: Count owned Orders, Addresses and ProductRequests through parent Order.CustomerId.
        // TODO 3: Return counts only, with no cross-customer data.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("DashboardService.AccountAsync is not implemented.");
    }
}
