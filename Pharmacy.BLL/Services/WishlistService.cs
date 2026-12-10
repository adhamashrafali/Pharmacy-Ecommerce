using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed class WishlistService(PharmacyDbContext db, UserManager<ApplicationUser> users) : IWishlistService
{
    public async Task<WishlistDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        await OrderService.RequireAsync(users, actor, [AppRoles.Customer], cancellationToken);
        return await ReadAsync(actor.UserId, cancellationToken);
    }

    public async Task<WishlistDto> ToggleAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default)
    {
        var ct = cancellationToken;
        await OrderService.RequireAsync(users, actor, [AppRoles.Customer], ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var item = await db.WishlistItems.SingleOrDefaultAsync(i => i.CustomerId == actor.UserId && i.ProductId == productId, ct);
        if (item is not null)
            db.WishlistItems.Remove(item);
        else
        {
            if (!await db.Products.AnyAsync(p => p.Id == productId && p.IsActive, ct))
                throw new BusinessException(BusinessError.NotFound, "Product not found.", "المنتج غير موجود.");
            db.WishlistItems.Add(new WishlistItem { CustomerId = actor.UserId, ProductId = productId, AddedAt = DateTime.UtcNow });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await ReadAsync(actor.UserId, ct);
    }

    private async Task<WishlistDto> ReadAsync(Guid owner, CancellationToken ct)
    {
        var items = await db.WishlistItems.AsNoTracking().Where(i => i.CustomerId == owner && i.Product.IsActive)
            .OrderByDescending(i => i.AddedAt).ThenBy(i => i.ProductId)
            .Include(i => i.Product).ThenInclude(p => p.Categories)
            .Include(i => i.Product).ThenInclude(p => p.ProductImage).ToListAsync(ct);
        return new WishlistDto(items.Select(i => i.Product).Select(p => new ProductDto(
            p.Id, p.NameAr, p.NameEn, p.DescriptionAr, p.DescriptionEn, p.Price,
            p.Categories.Select(c => c.Id).ToList(), p.BrandId, p.MaxOrderQuantity, p.IsActive, p.IsAvailable,
            p.ProductImage is { } image ? IdentityMappings.ToImageDto(image.Id, image.ObjectKey) : null)).ToList());
    }
}
