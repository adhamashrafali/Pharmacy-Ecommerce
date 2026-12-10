using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

[Authorize(Roles = AppRoles.Customer), AutoValidateAntiforgeryToken]
public sealed class CheckoutController(UiText ui, IOrderService orders, ICartService cart, IAddressService addresses, IReferenceDataService referenceData) : Controller
{
    [HttpGet] public Task<IActionResult> Index(CancellationToken cancellationToken) => Start(OrderType.Normal, cancellationToken);
    [HttpGet] public Task<IActionResult> Prescription(CancellationToken cancellationToken) => Start(OrderType.Prescription, cancellationToken);
    [HttpGet("/Checkout/RequestProduct")]
    [HttpGet("/Account/Request")]
    public Task<IActionResult> RequestProduct(CancellationToken cancellationToken) => Start(OrderType.Manual, cancellationToken);
    [HttpPost, RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone] public Task<IActionResult> Index(OrderSubmissionVm model, CancellationToken cancellationToken) => Submit(model, OrderType.Normal, cancellationToken);
    [HttpPost, RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone] public Task<IActionResult> Prescription(OrderSubmissionVm model, CancellationToken cancellationToken) => Submit(model, OrderType.Prescription, cancellationToken);
    [HttpPost("/Checkout/RequestProduct")]
    [HttpPost("/Account/Request")]
    [RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone]
    public Task<IActionResult> RequestProduct(OrderSubmissionVm model, CancellationToken cancellationToken) =>
        Submit(model, OrderType.Manual, cancellationToken);
    private async Task<IActionResult> Start(OrderType type, CancellationToken ct)
    {
        var model = new OrderSubmissionVm { Key = Guid.NewGuid().ToString() };
        try { await PopulateRealAsync(model, type, ct); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        if (type == OrderType.Normal && model.Cart.Lines.Count == 0) return RedirectToAction("Cart", "Store");
        model.AddressId = model.Addresses.FirstOrDefault()?.Id ?? 0;
        return View("Index", model);
    }

    private async Task PopulateRealAsync(OrderSubmissionVm model, OrderType type, CancellationToken ct)
    {
        model.OrderType = type;
        var actor = User.ToActor();
        model.Addresses = (await addresses.ListAsync(actor, ct)).Select(OrderViews.Address).ToList();
        ViewData["DeliveryZones"] = (await referenceData.GetAsync(actor, cancellationToken: ct)).Zones.Select(OrderViews.Zone).ToList();
        if (type == OrderType.Normal)
        {
            var current = await cart.GetAsync(actor, ct);
            model.Cart = new CartVm { Lines = current.Lines.Select(l => new CartLineVm(OrderViews.Product(l.Product), l.Quantity)).ToList() };
        }
    }

    private async Task<IActionResult> Submit(OrderSubmissionVm model, OrderType type, CancellationToken ct)
    {
        if (!Guid.TryParse(model.Key, out var key) || key == Guid.Empty) return BadRequest();
        try { await PopulateRealAsync(model, type, ct); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        if (model.Images.Count > 5) ModelState.AddModelError("Images", ui.T("الحد الأقصى خمس صور", "Attach at most five images."));
        var uploads = new List<UploadDto>();
        if (ModelState.IsValid)
        {
            foreach (var file in model.Images)
            {
                if (file.Length is <= 0 or > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError("Images", ui.T("الحد الأقصى 5 ميجابايت لكل صورة", "Each image must be at most 5 MB."));
                    break;
                }
                await using var stream = new MemoryStream();
                await file.CopyToAsync(stream, ct);
                uploads.Add(new UploadDto(file.FileName, file.ContentType, stream.ToArray()));
            }
        }
        if (!ModelState.IsValid) return View("Index", model);
        try
        {
            var order = await orders.SubmitAsync(User.ToActor(), new SubmitOrderDto(key, type, model.AddressId,
                model.ShippingName, model.ShippingPhone, model.UnavailablePolicy, model.Coupon, model.Description, uploads), ct);
            TempData["Message"] = ui.T("تم إرسال الطلب لمراجعة الصيدلي", "Order submitted for pharmacist review");
            return RedirectToAction("Order", "Account", new { id = order.Id });
        }
        catch (BusinessException ex) when (ex.Error is not BusinessError.Forbidden)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return View("Index", model);
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

}
