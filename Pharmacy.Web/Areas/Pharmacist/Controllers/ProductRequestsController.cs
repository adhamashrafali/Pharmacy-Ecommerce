using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.Interfaces;
using Pharmacy.Web.Controllers;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Areas.Pharmacist.Controllers;

[Area("Pharmacist"), Authorize(Policy = AppPolicies.PharmacistArea)]
public sealed class ProductRequestsController(IProductRequestService requests, Pharmacy.Web.Models.UiText ui) : StaffProductRequestsControllerBase(requests, ui)
{
}



//using System.Security.Claims;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Enums;

//namespace Pharmacy.Web.Areas.Pharmacist.Controllers;

//[Area("Pharmacist"), Authorize(Roles = AppRoles.Pharmacist), AutoValidateAntiforgeryToken]
//public sealed class ProductRequestsController(IProductRequestService requests, Pharmacy.Web.Models.UiText ui) : Controller
//{
//    private ActorDto Actor => new(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), User.FindFirstValue(ClaimTypes.Role)!);
//    public async Task<IActionResult> Index(ProductRequestStatus? status, int page = 1, CancellationToken cancellationToken = default)
//    {
//        var result = await requests.SearchAsync(Actor, status, page, 30, cancellationToken);
//        return View("~/Views/Shared/ProductRequestQueue.cshtml", result);
//    }
//    [HttpPost]
//    public async Task<IActionResult> Review(long requestId, ProductRequestStatus decision, string? notes, CancellationToken cancellationToken)
//    {
//        try { await requests.ReviewAsync(Actor, requestId, decision, notes, cancellationToken); TempData["Message"] = ui.T("تم حفظ المراجعة", "Review saved"); }
//        catch (BusinessException ex) { TempData["Message"] = ui.T(ex.MessageAr, ex.Message); }
//        return RedirectToAction(nameof(Index));
//    }
//}