using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;
namespace Pharmacy.Web.Areas.Pharmacist.Controllers;
[Area("Pharmacist"),Authorize(Roles=AppRoles.Pharmacist),AutoValidateAntiforgeryToken]
public sealed class DashboardController(IPharmacyUiService service,DevelopmentOrderWorkflows workflow):Pharmacy.Web.Controllers.OrderEditorControllerBase(service,workflow)
{
    public IActionResult Index()=>View(new DashboardVm(AppRoles.Pharmacist,UiService.State.Orders.ToList(),UiService.State.Products,UiService.State.Requests));
    public IActionResult Order(long id)
    {
        var order=UiService.State.Orders.FirstOrDefault(o=>o.Id==id);
        if(order==null)return NotFound();
        ViewData["StaffRole"]=AppRoles.Pharmacist; ViewData["DriverDelivery"]=false;
        return View("~/Views/Account/Order.cshtml",order);
    }
}

