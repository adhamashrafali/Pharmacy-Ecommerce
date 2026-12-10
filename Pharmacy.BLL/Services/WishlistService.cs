using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Pharmacy.BLL.Services;

public sealed class WishlistService : IWishlistService
{
    private readonly PharmacyDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public WishlistService(PharmacyDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    public async Task<WishlistDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        var items = await _db.WishlistItems.AsNoTracking()
            .Include(i => i.Product).ThenInclude(p => p.Categories)
            .Include(i => i.Product).ThenInclude(p => p.ProductImage)
            .Where(i => i.CustomerId == user.Id && i.Product.IsActive)
            .OrderByDescending(i => i.AddedAt).ThenBy(i => i.ProductId)
            .ToListAsync(cancellationToken);
        var products = items.Select(i =>
        {
            var product = i.Product;
            var image = product.ProductImage is null ? null : IdentityMappings.ToImageDto(product.ProductImage.Id, product.ProductImage.ObjectKey);
            return new ProductDto(product.Id, product.NameAr, product.NameEn, product.DescriptionAr, product.DescriptionEn,
                product.Price, product.Categories.OrderBy(c => c.Id).Select(c => c.Id).ToList(), product.BrandId,
                product.MaxOrderQuantity, product.IsActive, product.IsAvailable, image);
        }).ToList();
        return new WishlistDto(products);
    }

    public async Task<WishlistDto> ToggleAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default)
    {
        var user = await RequireCustomerAsync(actor, cancellationToken);
        if (productId <= 0) throw Invalid("The product ID is invalid.", "ProductId");
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var isActiveProduct = await _db.Products.AnyAsync(p => p.Id == productId && p.IsActive, cancellationToken);
        if (!isActiveProduct) throw NotFound();
        var existing = await _db.WishlistItems.SingleOrDefaultAsync(i => i.CustomerId == user.Id && i.ProductId == productId, cancellationToken);
        if (existing is not null)
        {
            _db.WishlistItems.Remove(existing);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await GetAsync(actor, cancellationToken);
        }

        var newItem = new WishlistItem { CustomerId = user.Id, ProductId = productId, AddedAt = DateTime.UtcNow };
        _db.WishlistItems.Add(newItem);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (_db.Entry(newItem).State == EntityState.Added) _db.Entry(newItem).State = EntityState.Detached;
            var createdByConcurrentToggle = await _db.WishlistItems.AsNoTracking()
                .AnyAsync(i => i.CustomerId == user.Id && i.ProductId == productId, cancellationToken);
            if (!createdByConcurrentToggle) throw;
        }
        return await GetAsync(actor, cancellationToken);
    }

    private async Task<ApplicationUser> RequireCustomerAsync(ActorDto actor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || actor.Role != AppRoles.Customer) throw Forbidden();
        var user = await _users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != AppRoles.Customer) throw Forbidden();
        return user;
    }

    private static BusinessException Invalid(string message, string? field = null) =>
        new(BusinessError.Validation, message, "تحقق من بيانات قائمة الأمنيات.", field);

    private static BusinessException Forbidden() =>
        new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");

    private static BusinessException NotFound() =>
        new(BusinessError.NotFound, "The product was not found.", "المنتج غير موجود.");
}
