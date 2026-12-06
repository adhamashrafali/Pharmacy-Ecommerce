using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IReferenceDataService
{
    Task<ReferenceDataDto> GetAsync(ActorDto? actor, bool includeInactive = false, CancellationToken cancellationToken = default);
    Task<CategoryDto> CreateCategoryAsync(ActorDto actor, CategoryInputDto input, CancellationToken cancellationToken = default);
    Task<CategoryDto> UpdateCategoryAsync(ActorDto actor, int id, CategoryInputDto input, CancellationToken cancellationToken = default);
    Task<BrandDto> CreateBrandAsync(ActorDto actor, BrandInputDto input, CancellationToken cancellationToken = default);
    Task<BrandDto> UpdateBrandAsync(ActorDto actor, int id, BrandInputDto input, CancellationToken cancellationToken = default);
    Task<DeliveryZoneDto> CreateDeliveryZoneAsync(ActorDto actor, DeliveryZoneInputDto input, CancellationToken cancellationToken = default);
    Task<DeliveryZoneDto> UpdateDeliveryZoneAsync(ActorDto actor, int id, DeliveryZoneInputDto input, CancellationToken cancellationToken = default);
}
