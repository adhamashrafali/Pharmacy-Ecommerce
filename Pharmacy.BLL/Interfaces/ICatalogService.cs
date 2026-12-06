using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface ICatalogService
{
    Task<PageDto<ProductDto>> SearchAsync(ActorDto? actor, ProductFilterDto filter, CancellationToken cancellationToken = default);
    Task<ProductDto> GetAsync(ActorDto? actor, long id, bool includeInactive = false, CancellationToken cancellationToken = default);
    Task<ProductDto> CreateAsync(ActorDto actor, ProductInputDto input, CancellationToken cancellationToken = default);
    Task<ProductDto> UpdateAsync(ActorDto actor, long id, ProductInputDto input, CancellationToken cancellationToken = default);
}
