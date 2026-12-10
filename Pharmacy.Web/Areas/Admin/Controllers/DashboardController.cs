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
    UiText ui,
    IDriverDirectory drivers,
    IOrderService orders,
    IOrderReviewService reviews,
    ICatalogService catalog,
    IReferenceDataService referenceData, ICouponService coupons, IDashboardService dashboard, IReportService reports)
    : Pharmacy.Web.Controllers.OrderEditorControllerBase(orders, reviews, drivers)
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken, OrderStatus? status = null, string? search = null, int page = 1)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var rows = await ListOrdersAsync(status, search, page, cancellationToken);
            var overview = await dashboard.GetAsync(User.ToActor(), cancellationToken);
            var references = await referenceData.GetAsync(User.ToActor(), includeInactive: true, cancellationToken);
            ViewBag.DashboardCategories = references.Categories;
            return View(new DashboardVm(AppRoles.Admin, rows, overview));
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    public Task<IActionResult> Order(long id, CancellationToken cancellationToken) =>
        ShowOrderAsync(id, AppRoles.Admin, cancellationToken);

    public async Task<IActionResult> Products(CancellationToken cancellationToken, int page = 1)
    {
        if (!ModelState.IsValid || page < 1) return BadRequest();

        try
        {
            var actor = CurrentActor();
            var result = await catalog.SearchAsync(actor, new ProductFilterDto(IncludeInactive: true, Sort: "featured", Page: page, PageSize: 30), cancellationToken);
            ViewBag.Page = result.Page;
            ViewBag.HasNext = (long)result.Page * result.PageSize < result.Total;
            var brands = (await referenceData.GetAsync(actor, includeInactive: true, cancellationToken)).Brands;
            ViewBag.BrandNames = brands.ToDictionary(b => b.Id, b => b.Name);
            return View(result.Items.Select(MapProduct).ToList());
        }
        catch (BusinessException ex)
        {
            TempData["Error"] = ui.T(ex.MessageAr, ex.Message);
            return View(new List<ProductVm>());
        }
    }

    public async Task<IActionResult> Product(long? id, CancellationToken cancellationToken)
    {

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

        if (section is not ("Categories" or "Brands" or "DeliveryZones" or "Coupons")) return NotFound();
        if (section is "Categories" or "Brands" or "DeliveryZones")
        {
            var data = await referenceData.GetAsync(CurrentActor(), includeInactive: true, cancellationToken);
            ViewBag.Brands = data.Brands.Select(b => new BrandVm { Id = b.Id, Name = b.Name, IsActive = b.IsActive }).OrderBy(b => b.Name).ToList();
            ViewBag.Categories = data.Categories.Select(c => new CategoryVm { Id = c.Id, NameAr = c.NameAr, NameEn = c.NameEn, IsActive = c.IsActive }).OrderBy(c => c.Id).ToList();
            ViewBag.Zones = data.Zones.Select(z => new ZoneVm { Id = z.Id, NameAr = z.NameAr, NameEn = z.NameEn, Value = z.Fee, IsActive = z.IsActive }).OrderBy(z => z.Id).ToList();
        }
        else
        {
            var rows = await coupons.SearchAsync(User.ToActor(), new CouponFilterDto(PageSize: 100), cancellationToken);
            var all = rows.Items.ToList();
            for (var page = 2; all.Count < rows.Total; page++)
            {
                var next = await coupons.SearchAsync(User.ToActor(), new CouponFilterDto(Page: page, PageSize: 100), cancellationToken);
                if (next.Items.Count == 0) break;
                all.AddRange(next.Items);
            }

            return View("Manage", new ManagementVm(section)
            {
                Coupons = all.Select(c => new CouponVm
                {
                    Id = c.Id, Code = c.Code, Description = c.Description, DiscountType = c.DiscountType,
                    Value = c.DiscountValue, StartsAt = c.StartsAt, EndsAt = c.EndsAt,
                    MinimumSubtotal = c.MinimumSubtotal, MaximumDiscount = c.MaximumDiscount,
                    GlobalLimit = c.GlobalLimit, LimitPerCustomer = c.LimitPerCustomer, IsActive = c.IsActive
                }).ToList(),
                CouponUsages = await coupons.UsagesAsync(User.ToActor(), cancellationToken: cancellationToken)
            });
        }
        return View("Manage", new ManagementVm(section));
    }

    [HttpPost]
    public async Task<IActionResult> SaveBrand(BrandVm model, CancellationToken cancellationToken)
    {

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
    public async Task<IActionResult> SaveCoupon(CouponVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return await Manage("Coupons", cancellationToken);
        var input = new CouponInputDto(model.Code, model.Description, model.DiscountType, model.Value,
            model.StartsAt, model.EndsAt, model.MinimumSubtotal, model.MaximumDiscount,
            model.GlobalLimit, model.LimitPerCustomer, model.IsActive);
        try
        {
            if (model.Id == 0) await coupons.CreateAsync(User.ToActor(), input, cancellationToken);
            else await coupons.UpdateAsync(User.ToActor(), model.Id, input, cancellationToken);
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.Validation or BusinessError.RuleViolation)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return await Manage("Coupons", cancellationToken);
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        TempData["Message"] = ui.T("تم حفظ الكوبون", "Coupon saved");
        return RedirectToAction(nameof(Manage), new { section = "Coupons" });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(CancelOrderVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        try { await Orders.CancelAsync(User.ToActor(), model.Id, model.Reason, cancellationToken); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        TempData["Message"] = ui.T("تم إلغاء الطلب", "Order cancelled");
        return RedirectToAction(nameof(Order), new { id = model.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Reports(DateTime? from, DateTime? to, OrderType? type,
        Guid? driverId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        var end = to?.Date;
        if (end == DateTime.MaxValue.Date) return BadRequest();
        var filter = new ReportFilterDto(from?.Date, end?.AddDays(1).AddMilliseconds(-1), type, driverId);
        try
        {
            var sales = await reports.SalesAsync(User.ToActor(), filter, cancellationToken);
            var delivery = await reports.DeliveryAsync(User.ToActor(), filter, cancellationToken);
            return View(new ReportsVm(sales, delivery, from, to, type, driverId));
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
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
        Image = dto.Image == null ? null : new UploadPreviewVm { Id = dto.Image.Id, Name = dto.Image.DisplayName }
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

}
