using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

[AutoValidateAntiforgeryToken]
public class StoreController(IPharmacyUiService service, UiText ui, ICatalogService catalog, IReferenceDataService referenceData) : Controller
{
    public async Task<IActionResult> Index(string? q, int? category, int? brandId, string sort = "featured", bool available = false, int page = 1, CancellationToken cancellationToken = default)
    {
        try
        {
            var actor = CurrentActorOrNull();
            var data = await referenceData.GetAsync(actor, includeInactive: false, cancellationToken);
            var result = await catalog.SearchAsync(actor, new ProductFilterDto(
                Search: q,
                CategoryId: category,
                BrandId: brandId,
                AvailableOnly: available,
                IncludeInactive: false,
                Sort: sort,
                Arabic: ui.Arabic,
                Page: page,
                PageSize: 8), cancellationToken);

            ViewBag.FilterCategories = data.Categories.Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).ToList();
            ViewBag.FilterBrands = data.Brands.Select(b => new BrandVm { Id = b.Id, Name = b.Name, IsActive = b.IsActive }).ToList();
            var brandNames = data.Brands.ToDictionary(b => b.Id, b => b.Name);

            return View(new CatalogVm
            {
                Products = result.Items.Select(dto => MapProduct(dto, brandNames)).ToList(),
                Q = q,
                Category = category,
                BrandId = brandId,
                Sort = sort,
                Available = available,
                Page = result.Page,
                Total = result.Total
            });
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ui.T(ex.MessageAr, ex.Message);
            ViewBag.FilterCategories = new List<CategoryVm>();
            ViewBag.FilterBrands = new List<BrandVm>();
            return View(new CatalogVm { Q = q, Category = category, BrandId = brandId, Sort = sort, Available = available, Page = 1, Total = 0 });
        }
    }

    public async Task<IActionResult> Details(long id, CancellationToken cancellationToken)
    {
        try
        {
            var dto = await catalog.GetAsync(CurrentActorOrNull(), id, includeInactive: false, cancellationToken);
            var refs = await referenceData.GetAsync(CurrentActorOrNull(), includeInactive: false, cancellationToken);
            var brandName = dto.BrandId.HasValue ? refs.Brands.FirstOrDefault(b => b.Id == dto.BrandId.Value)?.Name : null;
            var categoryNames = refs.Categories.Where(c => dto.CategoryIds.Contains(c.Id)).Select(c => ui.T(c.NameAr, c.NameEn)).ToList();
            ViewBag.BrandName = brandName;
            ViewBag.CategoryNames = categoryNames;
            var vm = MapProduct(dto, refs.Brands.ToDictionary(b => b.Id, b => b.Name));
            vm.BrandName = brandName ?? string.Empty;
            vm.CategoryNames = categoryNames;
            return View(vm);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound)
        {
            return NotFound();
        }
        catch (BusinessException)
        {
            return NotFound();
        }
    }

    public IActionResult Cart() => View(service.Cart());

    [Authorize(Roles = AppRoles.Customer)]
    public IActionResult Wishlist() => View(service.State.Products.Where(p => p.IsActive && service.State.Wishlist.Contains(p.Id)).ToList());

    [HttpPost, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Add(long id, int quantity = 1, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var p = await catalog.GetAsync(CurrentActorOrNull(), id, includeInactive: false, cancellationToken);
            if (!p.IsActive || !p.IsAvailable || quantity < 1 || (p.MaxOrderQuantity.HasValue && quantity > p.MaxOrderQuantity.Value))
                return BadRequest();

            // Keep existing session-cart behavior (cart domain is Developer 2 scope), but enforce DB availability.
            service.State.Cart.TryGetValue(id, out var current);
            var max = p.MaxOrderQuantity ?? int.MaxValue;
            var next = (long)current + quantity;
            service.State.Cart[id] = (int)Math.Min(max, next);
            service.Save();
            TempData["Message"] = ui.T("تمت إضافة المنتج إلى السلة", "Product added to your cart");
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/Store/Cart");
        }
        catch (BusinessException)
        {
            return BadRequest();
        }
    }

    [HttpPost, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Update(long id, int quantity, CancellationToken cancellationToken)
    {
        if (quantity < 0) return BadRequest();
        try
        {
            if (quantity == 0)
            {
                service.State.Cart.Remove(id);
                service.Save();
                return RedirectToAction(nameof(Cart));
            }

            var p = await catalog.GetAsync(CurrentActorOrNull(), id, includeInactive: false, cancellationToken);
            if (!p.IsActive || !p.IsAvailable || (p.MaxOrderQuantity.HasValue && quantity > p.MaxOrderQuantity.Value))
                return BadRequest();

            service.State.Cart[id] = quantity;
            service.Save();
            return RedirectToAction(nameof(Cart));
        }
        catch (BusinessException)
        {
            return BadRequest();
        }
    }

    [HttpPost, Authorize(Roles = AppRoles.Customer)]
    public async Task<IActionResult> Wish(long id, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var p = await catalog.GetAsync(CurrentActorOrNull(), id, includeInactive: false, cancellationToken);
            if (!p.IsActive) return NotFound();
            if (!service.State.Wishlist.Remove(id)) service.State.Wishlist.Add(id);
            service.Save();
            return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/Store/Wishlist");
        }
        catch (BusinessException)
        {
            return NotFound();
        }
    }

    [HttpPost]
    public IActionResult Language(string language, string? returnUrl)
    {
        Response.Cookies.Append("pharma-language", language == "en" ? "en" : "ar", new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, IsEssential = true, MaxAge = TimeSpan.FromDays(365) });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    private ActorDto? CurrentActorOrNull()
    {
        var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(idStr, out var id) || id == Guid.Empty || string.IsNullOrWhiteSpace(role))
            return null;
        return new ActorDto(id, role);
    }

    private static ProductVm MapProduct(ProductDto dto, IDictionary<int, string>? brandNames = null) => new()
    {
        Id = dto.Id,
        NameAr = dto.NameAr,
        NameEn = dto.NameEn,
        DescriptionAr = dto.DescriptionAr ?? string.Empty,
        DescriptionEn = dto.DescriptionEn ?? string.Empty,
        Price = dto.Price,
        CategoryIds = dto.CategoryIds.ToList(),
        BrandId = dto.BrandId,
        BrandName = dto.BrandId.HasValue && brandNames != null && brandNames.TryGetValue(dto.BrandId.Value, out var n) ? n : string.Empty,
        MaxOrderQuantity = dto.MaxOrderQuantity,
        IsActive = dto.IsActive,
        IsAvailable = dto.IsAvailable,
        Image = dto.Image == null ? null : new UploadPreviewVm { Id = dto.Image.Id, Name = dto.Image.DisplayName, ContentType = "image/*" }
    };
}

