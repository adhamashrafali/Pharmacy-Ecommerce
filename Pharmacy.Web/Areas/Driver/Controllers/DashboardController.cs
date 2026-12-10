using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Areas.Driver.Controllers;

[Area("Driver"), Authorize(Roles = AppRoles.Driver), AutoValidateAntiforgeryToken]
public sealed class DashboardController(IOrderService orders, IDashboardService dashboard) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken, OrderStatus? status = null, int page = 1)
    {
        var actor = User.ToActor();
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var result = await orders.SearchAsync(actor, new OrderFilterDto(Status: status, Page: page), cancellationToken);
            ViewData["OrderFilter"] = new OrderListFilter(status, null, result.Page, result.PageSize, result.Total);
            return View(new DashboardVm(AppRoles.Driver, result.Items.Select(OrderViews.Order).ToList(), await dashboard.GetAsync(actor, cancellationToken)));
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
    }

    public async Task<IActionResult> Order(long id, CancellationToken cancellationToken)
    {
        var actor = User.ToActor();
        OrderVm? order;
        try
        {
            order = OrderViews.Order(await orders.GetAsync(actor, id, cancellationToken));
        }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        if (order is null) return NotFound();
        ViewData["StaffRole"] = AppRoles.Driver;
        ViewData["DriverDelivery"] = true;
        return View("~/Views/Account/Order.cshtml", order);
    }
}
