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
public class AccountController(IPharmacyUiService service, UiText ui, IProductRequestService requestService, DevelopmentAccounts? demoAccounts = null, DevelopmentOrderWorkflows? workflow = null) : Controller
{
    private Guid CustomerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private ActorDto Actor => new(CustomerId, User.FindFirstValue(ClaimTypes.Role)!);

    public IActionResult Index() => View();
    public IActionResult Addresses() => View(service.State.Addresses.Where(a => a.CustomerId == CustomerId).ToList());
    public IActionResult Address(long? id, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        var address = service.State.Addresses.FirstOrDefault(x => x.Id == id && x.CustomerId == CustomerId);
        return id.HasValue && address == null ? NotFound() : View(address ?? new AddressVm());
    }
    [HttpPost]
    public IActionResult Address(AddressVm model, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (!service.State.Zones.Any(z => z.Id == model.ZoneId && z.IsActive)) ModelState.AddModelError("ZoneId", ui.T("اختر منطقة توصيل", "Select a delivery zone"));
        if (!ModelState.IsValid) return View(model);
        if (model.Id != 0 && !service.State.Addresses.Any(x => x.Id == model.Id && x.CustomerId == CustomerId)) return NotFound();
        model.CustomerId = CustomerId;
        if (model.Id == 0) model.Id = DateTime.UtcNow.Ticks;
        if (model.IsDefault) service.State.Addresses.Where(a => a.CustomerId == CustomerId).ToList().ForEach(a => a.IsDefault = false);
        model.Latitude = model.Latitude.HasValue ? decimal.Round(model.Latitude.Value, 6) : null;
        model.Longitude = model.Longitude.HasValue ? decimal.Round(model.Longitude.Value, 6) : null;
        service.State.Addresses.RemoveAll(a => a.Id == model.Id); service.State.Addresses.Add(model); service.Save();
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Addresses));
    }
    [HttpPost] public IActionResult DeleteAddress(long id) { service.State.Addresses.RemoveAll(a => a.Id == id && a.CustomerId == CustomerId); service.Save(); return RedirectToAction(nameof(Addresses)); }
    public IActionResult Orders() => View(service.State.Orders.Where(o => o.CustomerId == CustomerId).OrderByDescending(o => o.Id).ToList());
    public IActionResult Order(long id) { var o = service.State.Orders.FirstOrDefault(o => o.Id == id && o.CustomerId == CustomerId); return o == null ? NotFound() : View(o); }
    [HttpPost]
    public IActionResult Cancel(long id)
    {
        var o = service.State.Orders.FirstOrDefault(o => o.Id == id && o.CustomerId == CustomerId); if (o == null) return NotFound();
        lock (o)
        {
            if (o.Status != OrderStatus.PendingReview) return BadRequest();
            if (workflow is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
            workflow.Cancel(o, ui.T("إلغاء بواسطة العميل", "Cancelled by customer")); return RedirectToAction(nameof(Order), new { id });

        }
    }
    public async Task<IActionResult> Requests(CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return View(service.State.Requests.Where(r => service.State.Orders.Any(o => o.Id == r.OrderId && o.CustomerId == CustomerId)).ToList());
        var result = await requestService.SearchAsync(Actor, page: 1, pageSize: 100, cancellationToken: cancellationToken);
        return View("RequestsDatabase", result.Items);
    }

    [HttpGet, ActionName("Request")]
    public IActionResult ProductRequest(CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return RedirectToAction("RequestProduct", "Checkout");
        cancellationToken.ThrowIfCancellationRequested();
        return View("RequestProduct", new ManualProductRequestVm());
    }

    [HttpPost, ActionName("Request"), RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone]
    public async Task<IActionResult> SubmitProductRequest(ManualProductRequestVm model, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return RedirectToAction("RequestProduct", "Checkout");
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


//using Microsoft.AspNetCore.Authorization;
//using Pharmacy.DAL.Entities;
//using System.Security.Claims;
//using Pharmacy.DAL.Enums;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;

//namespace Pharmacy.Web.Controllers;
//[Authorize(Roles=AppRoles.Customer),AutoValidateAntiforgeryToken]
//public class AccountController(IPharmacyUiService service, UiText ui, IProductRequestService requestService, IHostEnvironment environment, DevelopmentOrderWorkflows? workflow = null) : Controller
//{
//    private Guid CustomerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
//    private ActorDto Actor => new(CustomerId, User.FindFirstValue(ClaimTypes.Role)!);

//    public IActionResult Index()=>View();
//    public IActionResult Addresses()=>View(service.State.Addresses.Where(a=>a.CustomerId==CustomerId).ToList());
//    public IActionResult Address(long? id, string? returnUrl)
//    {
//        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
//        var address = service.State.Addresses.FirstOrDefault(x => x.Id == id && x.CustomerId==CustomerId);
//        return id.HasValue && address == null ? NotFound() : View(address ?? new AddressVm());
//    }
//    [HttpPost] public IActionResult Address(AddressVm model, string? returnUrl)
//    {
//        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
//        if(!service.State.Zones.Any(z=>z.Id==model.ZoneId&&z.IsActive)) ModelState.AddModelError("ZoneId",ui.T("اختر منطقة توصيل","Select a delivery zone"));
//        if(!ModelState.IsValid)return View(model);
//        if(model.Id!=0&&!service.State.Addresses.Any(x=>x.Id==model.Id && x.CustomerId==CustomerId))return NotFound();
//        model.CustomerId=CustomerId;
//        if(model.Id==0)model.Id=DateTime.UtcNow.Ticks;
//        if(model.IsDefault)service.State.Addresses.Where(a=>a.CustomerId==CustomerId).ToList().ForEach(a=>a.IsDefault=false);
//        model.Latitude = model.Latitude.HasValue ? decimal.Round(model.Latitude.Value, 6) : null;
//        model.Longitude = model.Longitude.HasValue ? decimal.Round(model.Longitude.Value, 6) : null;
//        service.State.Addresses.RemoveAll(a=>a.Id==model.Id);service.State.Addresses.Add(model);service.Save();
//        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Addresses));
//    }
//    [HttpPost] public IActionResult DeleteAddress(long id){service.State.Addresses.RemoveAll(a=>a.Id==id && a.CustomerId==CustomerId);service.Save();return RedirectToAction(nameof(Addresses));}
//    public IActionResult Orders()=>View(service.State.Orders.Where(o=>o.CustomerId==CustomerId).OrderByDescending(o=>o.Id).ToList());
//    public IActionResult Order(long id){var o=service.State.Orders.FirstOrDefault(o=>o.Id==id && o.CustomerId==CustomerId);return o==null?NotFound():View(o);}
//    [HttpPost] public IActionResult Cancel(long id)
//    {
//        var o=service.State.Orders.FirstOrDefault(o=>o.Id==id && o.CustomerId==CustomerId);if(o==null)return NotFound();
//        lock(o)
//        {
//            if (o.Status != OrderStatus.PendingReview) return BadRequest();
//            if (workflow is null) return StatusCode(StatusCodes.Status503ServiceUnavailable);
//            workflow.Cancel(o, ui.T("إلغاء بواسطة العميل", "Cancelled by customer")); return RedirectToAction(nameof(Order), new { id });

//    }
//    }
//    //public IActionResult Requests()=>View(service.State.Requests.Where(r=>service.State.Orders.Any(o=>o.Id==r.OrderId&&o.CustomerId==CustomerId)).ToList());
//    //[HttpGet,ActionName("Request")] public IActionResult ProductRequest()=>RedirectToAction("RequestProduct","Checkout");
//    public async Task<IActionResult> Requests(CancellationToken cancellationToken)
//    {
//        if (environment.IsDevelopment()) return View(service.State.Requests.Where(r => service.State.Orders.Any(o => o.Id == r.OrderId && o.CustomerId == CustomerId)).ToList());
//        var result = await requestService.SearchAsync(Actor, page: 1, pageSize: 100, cancellationToken: cancellationToken);
//        return View("RequestsDatabase", result.Items);
//    }

//    [HttpGet, ActionName("Request")]
//    public IActionResult ProductRequest(CancellationToken cancellationToken)
//    {
//        if (environment.IsDevelopment()) return RedirectToAction("RequestProduct", "Checkout");
//        cancellationToken.ThrowIfCancellationRequested();
//        return View("RequestProduct", new ManualProductRequestVm());
//    }

//    [HttpPost, ActionName("Request"), RequestSizeLimit(30_000_000)]
//    public async Task<IActionResult> SubmitProductRequest(ManualProductRequestVm model, CancellationToken cancellationToken)
//    {
//        if (environment.IsDevelopment()) return RedirectToAction("RequestProduct", "Checkout");
//        if (model.Images.Count > 5) ModelState.AddModelError("Images", ui.T("الحد الأقصى خمس صور", "Maximum five images"));
//        if (string.IsNullOrWhiteSpace(model.Description) && model.Images.Count == 0) ModelState.AddModelError("Description", ui.T("أدخل وصفاً أو أرفق صورة للمنتج", "Enter a description or attach a product image"));
//        if (!ModelState.IsValid) return View("RequestProduct", model);
//        var uploads = new List<UploadDto>();
//        foreach (var file in model.Images)
//        {
//            if (file.Length is <= 0 or > 5 * 1024 * 1024) { ModelState.AddModelError("Images", ui.T("كل صورة يجب ألا تتجاوز 5 ميجابايت", "Each image must be no larger than 5 MB")); continue; }
//            await using var stream = new MemoryStream(); await file.CopyToAsync(stream, cancellationToken);
//            uploads.Add(new UploadDto(file.FileName, file.ContentType, stream.ToArray()));
//        }
//        if (!ModelState.IsValid) return View("RequestProduct", model);
//        try
//        {
//            await requestService.SubmitAsync(Actor, new SubmitManualRequestDto(model.Description, uploads), cancellationToken);
//            TempData["Message"] = ui.T("تم إرسال طلب المنتج للصيدلي", "Product request sent to the pharmacist");
//            return RedirectToAction(nameof(Requests));
//        }
//        catch (BusinessException ex)
//        {
//            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
//            return View("RequestProduct", model);
//        }
//    }

//}
