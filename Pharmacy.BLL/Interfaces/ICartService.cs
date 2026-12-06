using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface ICartService
{
    Task<CartDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task<CartDto> AddAsync(ActorDto actor, CartItemInputDto input, CancellationToken cancellationToken = default);
    Task<CartDto> UpdateAsync(ActorDto actor, CartItemInputDto input, CancellationToken cancellationToken = default);
}
