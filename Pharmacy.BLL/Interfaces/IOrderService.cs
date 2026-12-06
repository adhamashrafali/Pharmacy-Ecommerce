using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IOrderService
{
    Task<OrderDto> SubmitAsync(ActorDto actor, SubmitOrderDto input, CancellationToken cancellationToken = default);
    Task<PageDto<OrderDto>> SearchAsync(ActorDto actor, OrderFilterDto filter, CancellationToken cancellationToken = default);
    Task<OrderDto> GetAsync(ActorDto actor, long id, CancellationToken cancellationToken = default);
    Task CancelAsync(ActorDto actor, long id, string? reason, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductRequestDto>> RequestsAsync(ActorDto actor, CancellationToken cancellationToken = default);
}
