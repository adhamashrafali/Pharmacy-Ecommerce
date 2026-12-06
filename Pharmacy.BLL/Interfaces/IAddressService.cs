using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IAddressService
{
    Task<IReadOnlyList<AddressDto>> ListAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task<AddressDto> GetAsync(ActorDto actor, long id, CancellationToken cancellationToken = default);
    Task<AddressDto> CreateAsync(ActorDto actor, AddressInputDto input, CancellationToken cancellationToken = default);
    Task<AddressDto> UpdateAsync(ActorDto actor, long id, AddressInputDto input, CancellationToken cancellationToken = default);
    Task DeleteAsync(ActorDto actor, long id, CancellationToken cancellationToken = default);
}
