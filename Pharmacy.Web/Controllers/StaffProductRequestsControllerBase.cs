using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;

/// <summary>
/// Shared queue / detail / review actions for the Admin and Pharmacist product-request pages. The two area controllers only add
/// the [Area] attribute and their role policy; the views live in Views/Shared and pick the matching area navigation.
/// </summary>
[Authorize(Policy = AppPolicies.RequestReview), AutoValidateAntiforgeryToken]
public abstract class StaffProductRequestsControllerBase(IProductRequestService requests, UiText ui) : Controller
{
    private const int PageSize = 30;

    public async Task<IActionResult> Index(ProductRequestStatus? status, int page = 1, CancellationToken cancellationToken = default)
    {
        if (page < 1 || status.HasValue && !Enum.IsDefined(status.Value)) return NotFound();
        try
        {
            var result = await requests.QueueAsync(User.ToActor(), status, page, PageSize, cancellationToken);
            ViewData["Status"] = status;
            return View("~/Views/Shared/ProductRequestQueue.cshtml", result);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
    }

    public async Task<IActionResult> Details(long id, CancellationToken cancellationToken = default)
    {
        try { return View("~/Views/Shared/ProductRequestDetails.cshtml", await requests.GetForStaffAsync(User.ToActor(), id, cancellationToken)); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        { return ex.Error == BusinessError.Forbidden ? Forbid() : NotFound(); }
    }

    [HttpPost]
    public async Task<IActionResult> Review(long requestId, ProductRequestStatus decision, string? notes, string? returnTo, CancellationToken cancellationToken)
    {
        try
        {
            await requests.ReviewAsync(User.ToActor(), requestId, decision, notes, cancellationToken);
            TempData["Message"] = ui.T("تم حفظ المراجعة", "Review saved");
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
        catch (BusinessException ex) { TempData["Message"] = ui.T(ex.MessageAr, ex.Message); }
        return returnTo == "details" ? RedirectToAction(nameof(Details), new { id = requestId }) : RedirectToAction(nameof(Index));
    }
}
