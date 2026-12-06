using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IDeliveryService
{
    Task<OrderDto> AssignAsync(ActorDto actor, long orderId, Guid driverId, CancellationToken cancellationToken = default);
    Task<OrderDto> CompleteAsync(ActorDto actor, long orderId, CompleteDeliveryDto input, CancellationToken cancellationToken = default);
}
