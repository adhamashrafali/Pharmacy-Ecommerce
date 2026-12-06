using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface ICouponService
{
    Task<PageDto<CouponDto>> SearchAsync(ActorDto actor, CouponFilterDto filter, CancellationToken cancellationToken = default);
    Task<CouponDto> CreateAsync(ActorDto actor, CouponInputDto input, CancellationToken cancellationToken = default);
    Task<CouponDto> UpdateAsync(ActorDto actor, long id, CouponInputDto input, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CouponUsageDto>> UsagesAsync(ActorDto actor, long? couponId = null, CancellationToken cancellationToken = default);
    Task<CouponQuoteDto> QuoteAsync(ActorDto actor, string code, decimal subtotal, long? orderId = null, CancellationToken cancellationToken = default);
}
