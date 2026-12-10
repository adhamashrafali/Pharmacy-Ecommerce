using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Areas.Pharmacist.Controllers;

[Area("Pharmacist"), Authorize(Roles = AppRoles.Pharmacist), AutoValidateAntiforgeryToken]
public sealed class DashboardController(IOrderService orders, IOrderReviewService reviews,
    IDriverDirectory drivers, IDashboardService dashboard)
    : Pharmacy.Web.Controllers.OrderEditorControllerBase(orders, reviews, drivers)
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken, OrderStatus? status = null, string? search = null, int page = 1)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            return View(new DashboardVm(AppRoles.Pharmacist, await ListOrdersAsync(status, search, page, cancellationToken),
                await dashboard.GetAsync(User.ToActor(), cancellationToken)));
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    public Task<IActionResult> Order(long id, CancellationToken cancellationToken) =>
        ShowOrderAsync(id, AppRoles.Pharmacist, cancellationToken);
}
