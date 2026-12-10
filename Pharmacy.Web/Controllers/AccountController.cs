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

}
