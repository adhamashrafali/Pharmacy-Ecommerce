using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin), AutoValidateAntiforgeryToken]
public sealed class DashboardController(
    IPharmacyUiService service,
    UiText ui,
    IDriverDirectory drivers,
    DevelopmentOrderWorkflows workflow,
    ICatalogService catalog,
    IReferenceDataService referenceData, DevelopmentAccounts? demoAccounts = null) : Pharmacy.Web.Controllers.OrderEditorControllerBase(service, workflow)
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken) => View(new DashboardVm(AppRoles.Admin, UiService.State.Orders.ToList(), UiService.State.Products, UiService.State.Requests) { Drivers = (await drivers.ActiveDriversAsync(User, cancellationToken)).ToList() });

    public IActionResult Order(long id)
    {
        var order = UiService.State.Orders.FirstOrDefault(o => o.Id == id);
        if (order == null) return NotFound();
        ViewData["StaffRole"] = AppRoles.Admin; ViewData["DriverDelivery"] = false;
        return View("~/Views/Account/Order.cshtml", order);
    }

    public async Task<IActionResult> Products(CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return DemoProducts();

        try
        {
            var actor = CurrentActor();
            var page = await catalog.SearchAsync(actor, new ProductFilterDto(IncludeInactive: true, Sort: "featured", Page: 1, PageSize: 500), cancellationToken);
            var brands = (await referenceData.GetAsync(actor, includeInactive: true, cancellationToken)).Brands;
            ViewBag.BrandNames = brands.ToDictionary(b => b.Id, b => b.Name);
            return View(page.Items.Select(MapProduct).ToList());
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ui.T(ex.MessageAr, ex.Message);
            return View(new List<ProductVm>());
        }
    }

    public async Task<IActionResult> Product(long? id, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return DemoProduct(id); }

        try
        {
            await PopulateReferenceListsAsync(cancellationToken);
            if (!id.HasValue) return View(new ProductVm());
            var dto = await catalog.GetAsync(CurrentActor(), id.Value, includeInactive: true, cancellationToken);
            return View(MapProduct(dto));
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound)
        {
            return NotFound();
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ui.T(ex.MessageAr, ex.Message);
            return RedirectToAction(nameof(Products));
        }
    }

    [HttpPost, RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> Product(ProductVm model, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return await SaveDemoProductAsync(model); }

        model.CategoryIds = model.CategoryIds?.Distinct().ToList() ?? [];
        if (!ModelState.IsValid)
        {
            await PopulateReferenceListsAsync(cancellationToken);
            return View(model);
        }

        try
        {
            var actor = CurrentActor();
            UploadDto? image = null;
            if (model.ImageUpload != null)
            {
                image = await ToUploadDtoAsync(model.ImageUpload, cancellationToken);
                if (image == null)
                {
                    ModelState.AddModelError("ImageUpload", "Use a valid PNG/JPEG up to 5 MB / استخدم صورة PNG أو JPEG بحجم 5 ميجابايت كحد أقصى");
                    await PopulateReferenceListsAsync(cancellationToken);
                    return View(model);
                }
            }

            var input = new ProductInputDto(
                model.NameAr, model.NameEn, model.DescriptionAr, model.DescriptionEn,
                model.Price, model.CategoryIds, model.BrandId, model.MaxOrderQuantity,
                model.IsActive, model.IsAvailable, image, model.RemoveImage);

            if (model.Id == 0)
                await catalog.CreateAsync(actor, input, cancellationToken);
            else
                await catalog.UpdateAsync(actor, model.Id, input, cancellationToken);

            TempData["Message"] = ui.T("تم حفظ المنتج", "Product saved");
            return RedirectToAction(nameof(Products));
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? string.Empty, ui.T(ex.MessageAr, ex.Message));
            await PopulateReferenceListsAsync(cancellationToken);
            return View(model);
        }
    }

    public async Task<IActionResult> Manage(string section = "Categories", CancellationToken cancellationToken = default)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return DemoManage(section); }

        if (section is not ("Categories" or "Brands" or "DeliveryZones" or "Coupons")) return NotFound();
        if (section is "Categories" or "Brands" or "DeliveryZones")
        {
            var data = await referenceData.GetAsync(CurrentActor(), includeInactive: true, cancellationToken);
            ViewBag.Brands = data.Brands.Select(b => new BrandVm { Id = b.Id, Name = b.Name, IsActive = b.IsActive }).OrderBy(b => b.Name).ToList();
            ViewBag.Categories = data.Categories.Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).OrderBy(c => c.Id).ToList();
            ViewBag.Zones = data.Zones.Select(z => new ZoneVm { Id = z.Id, NameAr = z.NameAr, NameEn = z.NameEn, Value = z.Fee, IsActive = z.IsActive }).OrderBy(z => z.Id).ToList();
        }
        return View(new ManagementVm(section));
    }

    [HttpPost]
    public async Task<IActionResult> SaveBrand(BrandVm model, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return DemoSaveBrand(model); }

        if (!ModelState.IsValid) return await ManageInvalid("Brands", cancellationToken);
        try
        {
            var actor = CurrentActor();
            var input = new BrandInputDto(model.Name, model.IsActive);
            if (model.Id == 0) await referenceData.CreateBrandAsync(actor, input, cancellationToken);
            else await referenceData.UpdateBrandAsync(actor, model.Id, input, cancellationToken);
            TempData["Message"] = ui.T("تم حفظ العلامة التجارية", "Brand saved");
            return RedirectToAction(nameof(Manage), new { section = "Brands" });
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? string.Empty, ui.T(ex.MessageAr, ex.Message));
            return await ManageInvalid("Brands", cancellationToken);
        }
    }

    [HttpPost]
    public async Task<IActionResult> SaveCategory(CategoryVm model, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return DemoSaveCategory(model); }

        if (!ModelState.IsValid) return await ManageInvalid("Categories", cancellationToken);
        try
        {
            var actor = CurrentActor();
            var input = new CategoryInputDto(model.NameAr, model.NameEn, model.IsActive);
            if (model.Id == 0) await referenceData.CreateCategoryAsync(actor, input, cancellationToken);
            else await referenceData.UpdateCategoryAsync(actor, model.Id, input, cancellationToken);
            TempData["Message"] = ui.T("تم حفظ القسم", "Category saved");
            return RedirectToAction(nameof(Manage), new { section = "Categories" });
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? string.Empty, ui.T(ex.MessageAr, ex.Message));
            return await ManageInvalid("Categories", cancellationToken);
        }
    }

    [HttpPost]
    public async Task<IActionResult> SaveZone(ZoneVm model, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) { PopulateDemoReferenceLists(); return DemoSaveZone(model); }

        if (!ModelState.IsValid) return await ManageInvalid("DeliveryZones", cancellationToken);
        try
        {
            var actor = CurrentActor();
            var input = new DeliveryZoneInputDto(model.NameAr, model.NameEn, model.Value, model.IsActive);
            if (model.Id == 0) await referenceData.CreateDeliveryZoneAsync(actor, input, cancellationToken);
            else await referenceData.UpdateDeliveryZoneAsync(actor, model.Id, input, cancellationToken);
            TempData["Message"] = ui.T("تم حفظ منطقة التوصيل", "Delivery zone saved");
            return RedirectToAction(nameof(Manage), new { section = "DeliveryZones" });
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? string.Empty, ui.T(ex.MessageAr, ex.Message));
            return await ManageInvalid("DeliveryZones", cancellationToken);
        }
    }

    [HttpPost]
    public IActionResult SaveCoupon(CouponVm model)
    {
        model.Code = (model.Code ?? "").Trim();
        var rows = UiService.State.Coupons;
        if (rows.Any(r => r.Id != model.Id && r.Code.Equals(model.Code, StringComparison.OrdinalIgnoreCase))) ModelState.AddModelError("Code", "Coupon code already exists / كود الخصم موجود بالفعل");
        if (model.DiscountType == DiscountType.Percent && model.Value > 100) ModelState.AddModelError("Value", "Percentage cannot exceed 100 / النسبة لا تتجاوز 100");
        if (model.StartsAt > model.EndsAt) ModelState.AddModelError("EndsAt", "End must follow start / يجب أن يكون تاريخ النهاية بعد البداية");
        if (!ModelState.IsValid) return View("Manage", new ManagementVm("Coupons"));
        if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Coupons" });
    }

    [HttpPost]
    public IActionResult Cancel(CancelOrderVm model)
    {
        var order = UiService.State.Orders.FirstOrDefault(o => o.Id == model.Id); if (order == null) return NotFound();
        lock (order)
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(model.Reason) || order.Status is OrderStatus.Delivered or OrderStatus.Cancelled or OrderStatus.Returned) return BadRequest();
            Workflow.Cancel(order, model.Reason); return RedirectToAction(nameof(Order), new { id = order.Id });
        }
    }

    private async Task PopulateReferenceListsAsync(CancellationToken cancellationToken)
    {
        var data = await referenceData.GetAsync(CurrentActor(), includeInactive: true, cancellationToken);
        ViewBag.Brands = data.Brands.OrderBy(b => b.Name).Select(b => new BrandVm { Id = b.Id, Name = b.Name, IsActive = b.IsActive }).ToList();
        ViewBag.Categories = data.Categories.OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameEn).Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).ToList();
    }

    private async Task<IActionResult> ManageInvalid(string section, CancellationToken cancellationToken)
    {
        var data = await referenceData.GetAsync(CurrentActor(), includeInactive: true, cancellationToken);
        ViewBag.Brands = data.Brands.Select(b => new BrandVm { Id = b.Id, Name = b.Name, IsActive = b.IsActive }).OrderBy(b => b.Name).ToList();
        ViewBag.Categories = data.Categories.Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).OrderBy(c => c.Id).ToList();
        ViewBag.Zones = data.Zones.Select(z => new ZoneVm { Id = z.Id, NameAr = z.NameAr, NameEn = z.NameEn, Value = z.Fee, IsActive = z.IsActive }).OrderBy(z => z.Id).ToList();
        return View("Manage", new ManagementVm(section));
    }

    private ActorDto CurrentActor()
    {
        var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
        _ = Guid.TryParse(idStr, out var id);
        return new ActorDto(id, role);
    }

    private static ProductVm MapProduct(ProductDto dto) => new()
    {
        Id = dto.Id,
        NameAr = dto.NameAr,
        NameEn = dto.NameEn,
        DescriptionAr = dto.DescriptionAr ?? string.Empty,
        DescriptionEn = dto.DescriptionEn ?? string.Empty,
        Price = dto.Price,
        CategoryIds = dto.CategoryIds.ToList(),
        BrandId = dto.BrandId,
        MaxOrderQuantity = dto.MaxOrderQuantity,
        IsActive = dto.IsActive,
        IsAvailable = dto.IsAvailable,
        Image = dto.Image == null ? null : new UploadPreviewVm { Id = dto.Image.Id, Name = dto.Image.DisplayName, ContentType = "image/*" }
    };

    private static async Task<UploadDto?> ToUploadDtoAsync(IFormFile file, CancellationToken cancellationToken)
    {
        if (file == null || file.Length == 0) return null;
        if (file.Length > 5 * 1024 * 1024) return null;
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();
        var contentType = DetectContentType(bytes);
        if (contentType == null) return null;
        return new UploadDto(Path.GetFileName(file.FileName), contentType, bytes);
    }

    private static string? DetectContentType(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A) return "image/png";
        return null;
    }

    private void PopulateDemoReferenceLists()
    {
        ViewBag.Brands = UiService.State.Brands;
        ViewBag.Categories = UiService.State.Categories;
        ViewBag.Zones = UiService.State.Zones;
    }

    private IActionResult DemoProducts()
    {
        ViewBag.BrandNames = UiService.State.Brands.ToDictionary(b => b.Id, b => b.Name);
        return View("Products", UiService.State.Products);
    }
    private IActionResult DemoProduct(long? id) { var p = UiService.State.Products.FirstOrDefault(p => p.Id == id); return id.HasValue && p == null ? NotFound() : View("Product", p ?? new ProductVm()); }
    private async Task<IActionResult> SaveDemoProductAsync(ProductVm model)
    {
        var existing = UiService.State.Products.FirstOrDefault(p => p.Id == model.Id);
        if (model.Id != 0 && existing == null) return NotFound();
        model.CategoryIds = model.CategoryIds.Distinct().ToList();
        if (model.CategoryIds.Any(id => !UiService.State.Categories.Any(c => c.Id == id))) ModelState.AddModelError("CategoryIds", ui.T("اختر أقساماً صالحة", "Select valid categories"));
        if (model.BrandId.HasValue && !UiService.State.Brands.Any(b => b.Id == model.BrandId)) ModelState.AddModelError("BrandId", ui.T("اختر علامة تجارية صالحة", "Select a valid brand"));
        model.Image = existing?.Image;
        UploadPreviewVm? image = null;
        if (model.ImageUpload != null)
        { image = await DevelopmentUiImages.Read(model.ImageUpload); if (image == null) ModelState.AddModelError("ImageUpload", "Use a valid PNG/JPEG up to 5 MB / استخدم صورة صالحة حتى 5 ميجابايت"); }
        if (!ModelState.IsValid) return View("Product", model);
        if (existing != null) { model.Color = existing.Color; model.Pack = existing.Pack; }
        else model.Id = UiService.State.Products.Select(p => p.Id).DefaultIfEmpty().Max() + 1;
        if (model.RemoveImage) model.Image = null;
        if (image != null) { DevelopmentUiImages.Assign(image, "products"); model.Image = image; }
        model.ImageUpload = null; model.RemoveImage = false;
        UiService.State.Products.RemoveAll(p => p.Id == model.Id); UiService.State.Products.Add(model); UiService.Save(); return RedirectToAction(nameof(Products));
    }
    private IActionResult DemoManage(string section = "Categories") => section is "Categories" or "Brands" or "DeliveryZones" or "Coupons" ? View("Manage", new ManagementVm(section)) : NotFound();
    private IActionResult DemoSaveBrand(BrandVm model)
    {
        model.Name = (model.Name ?? "").Trim();
        if (UiService.State.Brands.Any(b => b.Id != model.Id && b.Name.Equals(model.Name, StringComparison.OrdinalIgnoreCase))) ModelState.AddModelError("Name", "Brand name already exists / الاسم مستخدم");
        if (!ModelState.IsValid) return DemoManage("Brands");
        var rows = UiService.State.Brands; if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Brands" });
    }
    private IActionResult DemoSaveCategory(CategoryVm model)
    {
        if (!ModelState.IsValid) return DemoManage("Categories");
        var rows = UiService.State.Categories; var previous = rows.FirstOrDefault(r => r.Id == model.Id);
        if (model.Id != 0 && previous == null) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        model.Symbol = previous?.Symbol ?? "✚"; rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Categories" });
    }
    private IActionResult DemoSaveZone(ZoneVm model)
    {
        if (UiService.State.Zones.Any(z => z.Id != model.Id && (z.NameAr == model.NameAr || z.NameEn == model.NameEn))) ModelState.AddModelError("NameEn", "Zone name already exists / الاسم مستخدم");
        if (!ModelState.IsValid) return DemoManage("DeliveryZones");
        var rows = UiService.State.Zones; if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "DeliveryZones" });
    }
}
