using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface ICouponService
{
    Task<PageDto<CouponDto>> SearchAsync(ActorDto actor, CouponFilterDto filter, CancellationToken cancellationToken = default);
    Task<CouponDto> CreateAsync(ActorDto actor, CouponInputDto input, CancellationToken cancellationToken = default);
    Task<CouponDto> UpdateAsync(ActorDto actor, long id, CouponInputDto input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CouponUsageDto>> UsagesAsync(ActorDto actor, long? couponId = null, CancellationToken cancellationToken = default);
    Task<CouponQuoteDto> QuoteAsync(ActorDto actor, string code, decimal subtotal, long? orderId = null, CancellationToken cancellationToken = default);

    // Used by the checkout (Developer 1's order service) inside its own transaction.
    Task<CouponQuoteDto> ReserveCouponAsync(ActorDto actor, string code, decimal subtotal, long orderId, CancellationToken cancellationToken = default);
    Task RedeemCouponAsync(long orderId, CancellationToken cancellationToken = default);
    Task ReleaseCouponAsync(long orderId, CancellationToken cancellationToken = default);
}