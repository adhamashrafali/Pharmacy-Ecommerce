using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;

namespace Pharmacy.BLL.Services;

public sealed class DeliveryService : IDeliveryService
{
    private readonly PharmacyDbContext _db;

    public DeliveryService(PharmacyDbContext db)
    {
        _db = db;
    }

    public Task<OrderDto> AssignAsync(ActorDto actor, long orderId, Guid driverId, CancellationToken cancellationToken = default)
    {
        // TODO 1: Validate IDs and require active Admin or Pharmacist.
        // TODO 2: Load Order and current status; load selected ApplicationUser with Identity memberships.
        // TODO 3: Require active user with exactly Driver role and order Status Preparing. Reject pending or terminal orders.
        // TODO 4: In one transaction with atomic state validation set DriverId and OutForDelivery together, update UpdatedAt and save.
        // TODO 5: Return updated OrderDto including assigned driver name; driver queue must query the same Orders data immediately.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("DeliveryService.AssignAsync is not implemented.");
    }

    public Task<OrderDto> CompleteAsync(ActorDto actor, long orderId, CompleteDeliveryDto input, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require active Admin/Pharmacist or the assigned Driver; verify actual driver ownership in the query.
        // TODO 2: Validate confirmed=true and outcome exactly Delivered or Returned; load current order and coupon usage.
        // TODO 3: Require OutForDelivery and atomically recheck inside transaction. Delivered/Returned/Cancelled are final and cannot change again.
        // TODO 4: Set outcome and UpdatedAt; coupon usage becomes Used on delivery or Released on return. Save atomically.
        // TODO 5: Return updated order; completed sales queries count only Delivered. No additional delivery attempt/history tables.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("DeliveryService.CompleteAsync is not implemented.");
    }
}
