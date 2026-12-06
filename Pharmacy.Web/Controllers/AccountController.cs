using Microsoft.AspNetCore.Authorization;
using Pharmacy.DAL.Entities;
using System.Security.Claims;
using Pharmacy.DAL.Enums;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;
[Authorize(Roles=AppRoles.Customer),AutoValidateAntiforgeryToken]
public class AccountController(IPharmacyUiService service,UiText ui,DevelopmentOrderWorkflows workflow):Controller
{
    private Guid CustomerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public IActionResult Index()=>View();
    public IActionResult Addresses()=>View(service.State.Addresses.Where(a=>a.CustomerId==CustomerId).ToList());
    public IActionResult Address(long? id, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        var address = service.State.Addresses.FirstOrDefault(x => x.Id == id && x.CustomerId==CustomerId);
        return id.HasValue && address == null ? NotFound() : View(address ?? new AddressVm());
    }
    [HttpPost] public IActionResult Address(AddressVm model, string? returnUrl)
    {
        ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
        if(!service.State.Zones.Any(z=>z.Id==model.ZoneId&&z.IsActive)) ModelState.AddModelError("ZoneId",ui.T("اختر منطقة توصيل","Select a delivery zone"));
        if(!ModelState.IsValid)return View(model);
        if(model.Id!=0&&!service.State.Addresses.Any(x=>x.Id==model.Id && x.CustomerId==CustomerId))return NotFound();
        model.CustomerId=CustomerId;
        if(model.Id==0)model.Id=DateTime.UtcNow.Ticks;
        if(model.IsDefault)service.State.Addresses.Where(a=>a.CustomerId==CustomerId).ToList().ForEach(a=>a.IsDefault=false);
        model.Latitude = model.Latitude.HasValue ? decimal.Round(model.Latitude.Value, 6) : null;
        model.Longitude = model.Longitude.HasValue ? decimal.Round(model.Longitude.Value, 6) : null;
        service.State.Addresses.RemoveAll(a=>a.Id==model.Id);service.State.Addresses.Add(model);service.Save();
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Addresses));
    }
    [HttpPost] public IActionResult DeleteAddress(long id){service.State.Addresses.RemoveAll(a=>a.Id==id && a.CustomerId==CustomerId);service.Save();return RedirectToAction(nameof(Addresses));}
    public IActionResult Orders()=>View(service.State.Orders.Where(o=>o.CustomerId==CustomerId).OrderByDescending(o=>o.Id).ToList());
    public IActionResult Order(long id){var o=service.State.Orders.FirstOrDefault(o=>o.Id==id && o.CustomerId==CustomerId);return o==null?NotFound():View(o);}
    [HttpPost] public IActionResult Cancel(long id)
    {
        var o=service.State.Orders.FirstOrDefault(o=>o.Id==id && o.CustomerId==CustomerId);if(o==null)return NotFound();
        lock(o)
        {
        if(o.Status!=OrderStatus.PendingReview)return BadRequest();workflow.Cancel(o,ui.T("إلغاء بواسطة العميل","Cancelled by customer"));return RedirectToAction(nameof(Order),new{id});
        }
    }
    public IActionResult Requests()=>View(service.State.Requests.Where(r=>service.State.Orders.Any(o=>o.Id==r.OrderId&&o.CustomerId==CustomerId)).ToList());
    [HttpGet,ActionName("Request")] public IActionResult ProductRequest()=>RedirectToAction("RequestProduct","Checkout");
}
