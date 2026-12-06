using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;
namespace Pharmacy.Web.Areas.Driver.Controllers;
[Area("Driver"),Authorize(Roles=AppRoles.Driver),AutoValidateAntiforgeryToken]
public sealed class DashboardController(IPharmacyUiService service):Controller
{
    public IActionResult Index()=>View(new DashboardVm(AppRoles.Driver,service.State.Orders.Where(o=>o.DriverId==Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)).ToList(),service.State.Products,service.State.Requests));
    public IActionResult Order(long id)
    {
        var order=service.State.Orders.Where(o=>o.DriverId==Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)).FirstOrDefault(o=>o.Id==id);
        if(order==null)return NotFound();
        ViewData["StaffRole"]=AppRoles.Driver; ViewData["DriverDelivery"]=true;
        return View("~/Views/Account/Order.cshtml",order);
    }
}
