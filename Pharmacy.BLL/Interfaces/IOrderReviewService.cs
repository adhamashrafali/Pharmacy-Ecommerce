using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IOrderReviewService
{
    Task<OrderEditorDto> GetAsync(ActorDto actor, long orderId, CancellationToken cancellationToken = default);
    Task<ReviewQuoteDto> QuoteAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default);
    Task<OrderDto> SaveAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default);
    Task<OrderDto> ApproveAsync(ActorDto actor, long orderId, ReviewOrderDto input, CancellationToken cancellationToken = default);
    Task RejectAsync(ActorDto actor, long orderId, string reason, CancellationToken cancellationToken = default);
}
