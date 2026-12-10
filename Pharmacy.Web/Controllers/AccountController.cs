using Microsoft.AspNetCore.Authorization;
using Pharmacy.DAL.Entities;
using System.Security.Claims;
using Pharmacy.DAL.Enums;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;

namespace Pharmacy.Web.Controllers;

[Authorize(Roles = AppRoles.Customer), AutoValidateAntiforgeryToken]
public class AccountController(UiText ui, IProductRequestService requestService, IOrderService orders, IAddressService addresses, IReferenceDataService referenceData, IDashboardService dashboard) : Controller
{
    private Guid CustomerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private ActorDto Actor => new(CustomerId, User.FindFirstValue(ClaimTypes.Role)!);

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try { return View(await dashboard.AccountAsync(Actor, cancellationToken)); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }
    public async Task<IActionResult> Addresses(CancellationToken cancellationToken)
    {
        try { return View((await addresses.ListAsync(Actor, cancellationToken)).Select(OrderViews.Address).ToList()); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    [HttpGet]
    public async Task<IActionResult> Address(long? id, string? returnUrl, CancellationToken cancellationToken)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        try
        {
            await LoadZonesAsync(cancellationToken);
            return View(id.HasValue ? OrderViews.Address(await addresses.GetAsync(Actor, id.Value, cancellationToken)) : new AddressVm());
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    [HttpPost]
    public async Task<IActionResult> Address(AddressVm model, string? returnUrl, CancellationToken cancellationToken)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        await LoadZonesAsync(cancellationToken);
        if (!ModelState.IsValid) return View(model);
        var input = new AddressInputDto(model.Label, model.ZoneId, model.Governorate, model.City, model.District,
            model.Street, model.BuildingNumber, model.Floor, model.Apartment, model.Landmark, model.Directions,
            model.Latitude, model.Longitude, model.IsDefault);
        try
        {
            if (model.Id == 0) await addresses.CreateAsync(Actor, input, cancellationToken);
            else await addresses.UpdateAsync(Actor, model.Id, input, cancellationToken);
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Addresses));
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.Validation or BusinessError.RuleViolation)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return View(model);
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    [HttpPost]
    public async Task<IActionResult> DeleteAddress(long id, CancellationToken cancellationToken)
    {
        try { await addresses.DeleteAsync(Actor, id, cancellationToken); return RedirectToAction(nameof(Addresses)); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    private async Task LoadZonesAsync(CancellationToken ct) =>
        ViewData["DeliveryZones"] = (await referenceData.GetAsync(Actor, cancellationToken: ct)).Zones.Select(OrderViews.Zone).ToList();

    public async Task<IActionResult> Orders(CancellationToken cancellationToken, OrderStatus? status = null, int page = 1)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var result = await orders.SearchAsync(Actor, new OrderFilterDto(Status: status, Page: page), cancellationToken);
            ViewData["OrderFilter"] = new OrderListFilter(status, null, result.Page, result.PageSize, result.Total);
            return View(result.Items.Select(OrderViews.Order).ToList());
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    public async Task<IActionResult> Order(long id, CancellationToken cancellationToken)
    {
        try { return View(OrderViews.Order(await orders.GetAsync(Actor, id, cancellationToken))); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(long id, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        var reason = ui.T("إلغاء بواسطة العميل", "Cancelled by customer");
        try { await orders.CancelAsync(Actor, id, reason, cancellationToken); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        TempData["Message"] = ui.T("تم إلغاء الطلب", "Order cancelled");
        return RedirectToAction(nameof(Order), new { id });
    }

    public async Task<IActionResult> Requests(CancellationToken cancellationToken)
    {
        var result = await requestService.SearchAsync(Actor, page: 1, pageSize: 100, cancellationToken: cancellationToken);
        return View("RequestsDatabase", result.Items);
    }

    [HttpGet, ActionName("Request")]
    public IActionResult ProductRequest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return View("RequestProduct", new ManualProductRequestVm());
    }

    [HttpPost, ActionName("Request"), RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone]
    public async Task<IActionResult> SubmitProductRequest(ManualProductRequestVm model, CancellationToken cancellationToken)
    {
        if (model.Images.Count > 5) ModelState.AddModelError("Images", ui.T("الحد الأقصى خمس صور", "Maximum five images"));
        if (string.IsNullOrWhiteSpace(model.Description) && model.Images.Count == 0) ModelState.AddModelError("Description", ui.T("أدخل وصفاً أو أرفق صورة للمنتج", "Enter a description or attach a product image"));
        if (!ModelState.IsValid) return View("RequestProduct", model);
        var uploads = new List<UploadDto>();
        foreach (var file in model.Images)
        {
            if (file.Length is <= 0 or > 5 * 1024 * 1024) { ModelState.AddModelError("Images", ui.T("كل صورة يجب ألا تتجاوز 5 ميجابايت", "Each image must be no larger than 5 MB")); continue; }
            await using var stream = new MemoryStream(); await file.CopyToAsync(stream, cancellationToken);
            uploads.Add(new UploadDto(file.FileName, file.ContentType, stream.ToArray()));
        }
        if (!ModelState.IsValid) return View("RequestProduct", model);
        try
        {
            await requestService.SubmitAsync(Actor, new SubmitManualRequestDto(model.Description, uploads), cancellationToken);
            TempData["Message"] = ui.T("تم إرسال طلب المنتج للصيدلي", "Product request sent to the pharmacist");
            return RedirectToAction(nameof(Requests));
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return View("RequestProduct", model);
        }
    }

}
