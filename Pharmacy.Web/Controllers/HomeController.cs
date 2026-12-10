using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.Web.Models;
using System.Diagnostics;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers
{
    public class HomeController(Pharmacy.Web.Services.IPharmacyUiService service, ICatalogService catalog, IReferenceDataService referenceData, Pharmacy.Web.Services.DevelopmentAccounts? demoAccounts = null) : Controller
    {
        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            if (demoAccounts is not null) return View(service.State.Products.Where(p => p.IsActive).Take(4).ToList());

            try
            {
                var actor = CurrentActorOrNull();
                var page = await catalog.SearchAsync(actor, new ProductFilterDto(AvailableOnly: false, IncludeInactive: false, Sort: "featured", Page: 1, PageSize: 4), cancellationToken);
                var refs = await referenceData.GetAsync(actor, includeInactive: false, cancellationToken);
                var brandNames = refs.Brands.ToDictionary(b => b.Id, b => b.Name);
                ViewBag.Categories = refs.Categories.Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).ToList();
                var products = page.Items.Select(dto => new ProductVm
                {
                    Id = dto.Id,
                    NameAr = dto.NameAr,
                    NameEn = dto.NameEn,
                    DescriptionAr = dto.DescriptionAr ?? string.Empty,
                    DescriptionEn = dto.DescriptionEn ?? string.Empty,
                    Price = dto.Price,
                    CategoryIds = dto.CategoryIds.ToList(),
                    BrandId = dto.BrandId,
                    BrandName = dto.BrandId.HasValue && brandNames.TryGetValue(dto.BrandId.Value, out var n) ? n : string.Empty,
                    MaxOrderQuantity = dto.MaxOrderQuantity,
                    IsActive = dto.IsActive,
                    IsAvailable = dto.IsAvailable,
                    Image = dto.Image == null ? null : new UploadPreviewVm { Id = dto.Image.Id, Name = dto.Image.DisplayName, ContentType = "image/*" }
                }).ToList();
                return View(products);
            }
            catch (BusinessException)
            {
                return View(service.State.Products.Where(p => p.IsActive).Take(4).ToList());
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private ActorDto? CurrentActorOrNull()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var role = User.FindFirstValue(ClaimTypes.Role);
            if (!Guid.TryParse(idStr, out var id) || id == Guid.Empty || string.IsNullOrWhiteSpace(role))
                return null;
            return new ActorDto(id, role);
        }
    }
}
