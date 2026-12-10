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

[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Pharmacist + "," + AppRoles.Driver), AutoValidateAntiforgeryToken]
public sealed class DeliveryController(IDeliveryService delivery) : Controller
{
    [HttpPost, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Pharmacist)]
    public async Task<IActionResult> Assign(long id, Guid driverId, CancellationToken cancellationToken)
    {
        try { await delivery.AssignAsync(User.ToActor(), id, driverId, cancellationToken); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        return Details(id);
    }

    [HttpPost]
    public async Task<IActionResult> Complete(long id, CancellationToken cancellationToken, bool confirmed = false, OrderStatus outcome = OrderStatus.Delivered)
    {
        if (!ModelState.IsValid) return BadRequest();
        try { await delivery.CompleteAsync(User.ToActor(), id, new CompleteDeliveryDto(outcome, confirmed), cancellationToken); }
        catch (BusinessException ex) { return OrderViews.Error(this, ex); }
        return Details(id);
    }

    private IActionResult Details(long id) => RedirectToAction("Order", "Dashboard", new { area = User.FindFirstValue(ClaimTypes.Role), id });
}
