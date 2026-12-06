using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IWishlistService
{
    Task<WishlistDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task<WishlistDto> ToggleAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default);
}
