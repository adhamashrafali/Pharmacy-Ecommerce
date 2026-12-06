using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;

namespace Pharmacy.BLL.Services;

public sealed class WishlistService : IWishlistService
{
    private readonly PharmacyDbContext _db;

    public WishlistService(PharmacyDbContext db)
    {
        _db = db;
    }

    public Task<WishlistDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require active Customer; query WishlistItems by authenticated Guid only.
        // TODO 2: Join eligible Products and optional single images; project wishlist products without private data.
        // TODO 3: Return WishlistDto; an empty owned wishlist is a legitimate empty result after implementation.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("WishlistService.GetAsync is not implemented.");
    }

    public Task<WishlistDto> ToggleAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require active Customer and valid active Product ID.
        // TODO 2: Query WishlistItem by composite CustomerId/ProductId; add if absent or remove if present.
        // TODO 3: Handle unique-key races atomically; return the updated owned wishlist.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("WishlistService.ToggleAsync is not implemented.");
    }
}
