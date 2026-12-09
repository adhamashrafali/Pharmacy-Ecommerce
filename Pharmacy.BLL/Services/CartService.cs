using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public class CartService : ICartService
{
    private readonly PharmacyDbContext _db;
    public CartService(PharmacyDbContext db) => _db = db;

    public async Task<CartDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var items = await _db.CartItems.AsNoTracking()
            .Where(i => i.CustomerId == actor.UserId)
            .Include(i => i.Product).ThenInclude(p => p.Categories)
            .OrderBy(i => i.ProductId)
            .ToListAsync(cancellationToken);

        var lines = items.Select(i => new CartLineDto(
            ToDto(i.Product), i.Quantity, i.Product.Price * i.Quantity)).ToList();

        return new CartDto(lines, lines.Sum(l => l.LineTotal));
    }

    public async Task<CartDto> AddAsync(ActorDto actor, CartItemInputDto input, CancellationToken cancellationToken = default)
    {
        if (input.Quantity <= 0) throw new InvalidOperationException("Quantity must be greater than zero.");

        var product = await _db.Products.AsNoTracking()
            .Where(p => p.Id == input.ProductId)
            .Select(p => new { p.IsActive, p.IsAvailable, p.MaxOrderQuantity })
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null) throw new InvalidOperationException("Product not found.");
        if (!product.IsActive || !product.IsAvailable)
            throw new InvalidOperationException("This product is not available right now.");

        var cart = await _db.Carts.FirstOrDefaultAsync(c => c.CustomerId == actor.UserId, cancellationToken);
        if (cart is null)
        {
            _db.Carts.Add(new Cart { CustomerId = actor.UserId, UpdatedAt = DateTime.UtcNow });
            await _db.SaveChangesAsync(cancellationToken);
        }
        else cart.UpdatedAt = DateTime.UtcNow;

        var item = await _db.CartItems.FirstOrDefaultAsync(
            i => i.CustomerId == actor.UserId && i.ProductId == input.ProductId, cancellationToken);

        var quantity = (item?.Quantity ?? 0) + input.Quantity;
        if (product.MaxOrderQuantity is int max && quantity > max)
            throw new InvalidOperationException($"You can order at most {max} of this item.");

        if (item is null)
            _db.CartItems.Add(new CartItem { CustomerId = actor.UserId, ProductId = input.ProductId, Quantity = input.Quantity });
        else item.Quantity = quantity;

        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(actor, cancellationToken);
    }

    public async Task<CartDto> UpdateAsync(ActorDto actor, CartItemInputDto input, CancellationToken cancellationToken = default)
    {
        var item = await _db.CartItems.FirstOrDefaultAsync(
            i => i.CustomerId == actor.UserId && i.ProductId == input.ProductId, cancellationToken);
        if (item is null) throw new InvalidOperationException("This item is not in your cart.");

        if (input.Quantity <= 0)
        {
            _db.CartItems.Remove(item);
        }
        else
        {
            var max = await _db.Products.AsNoTracking()
                .Where(p => p.Id == input.ProductId)
                .Select(p => p.MaxOrderQuantity)
                .FirstOrDefaultAsync(cancellationToken);
            if (max is int m && input.Quantity > m)
                throw new InvalidOperationException($"You can order at most {m} of this item.");
            item.Quantity = input.Quantity;
        }

        var cart = await _db.Carts.FirstOrDefaultAsync(c => c.CustomerId == actor.UserId, cancellationToken);
        if (cart is not null) cart.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        return await GetAsync(actor, cancellationToken);
    }
    private static ProductDto ToDto(Product p) => new(
        p.Id, p.NameAr, p.NameEn, p.DescriptionAr, p.DescriptionEn, p.Price,
        p.Categories.Select(c => c.Id).ToList(), p.BrandId, p.MaxOrderQuantity,
        p.IsActive, p.IsAvailable, null);
}