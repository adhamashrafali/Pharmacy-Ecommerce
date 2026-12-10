using System.Security.Claims;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;

namespace Pharmacy.Web.Services;

public sealed class StorefrontNavigation(IWishlistService wishlist, IReferenceDataService referenceData)
{
    private Task<HashSet<long>>? savedProducts;

    public Task<HashSet<long>> SavedProductsAsync(ClaimsPrincipal user, CancellationToken ct) =>
        savedProducts ??= LoadSavedProductsAsync(user, ct);

    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(CancellationToken ct) =>
        (await referenceData.GetAsync(null, cancellationToken: ct)).Categories;

    private async Task<HashSet<long>> LoadSavedProductsAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        if (!user.IsInRole(AppRoles.Customer)) return [];
        var current = await wishlist.GetAsync(user.ToActor(), ct);
        return current.Products.Select(p => p.Id).ToHashSet();
    }
}
