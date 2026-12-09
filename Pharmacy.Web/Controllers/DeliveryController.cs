using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;
namespace Pharmacy.Web.Controllers;

[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Pharmacist + "," + AppRoles.Driver), AutoValidateAntiforgeryToken]
public sealed class DeliveryController(IPharmacyUiService service, IDriverDirectory drivers) : Controller
{
    [HttpPost, Authorize(Roles = AppRoles.Admin + "," + AppRoles.Pharmacist)]
    public async Task<IActionResult> Assign(long id, Guid driverId, CancellationToken cancellationToken)
    {
        var order = service.State.Orders.FirstOrDefault(o => o.Id == id);
        if (order == null) return NotFound();
        var driver = await drivers.FindAsync(User, driverId, cancellationToken);
        lock (order)
        {
            if (order.Status != OrderStatus.Preparing || driver is not { IsActive: true, Role: AppRoles.Driver }) return BadRequest();
            // One development command; production requires a transaction and atomic state check.
            order.DriverId = driverId;
            order.Status = OrderStatus.OutForDelivery;
            order.UpdatedAt = DateTime.UtcNow;
            service.Save();
        }
        return Details(id);
    }
    [HttpPost]
    public IActionResult Complete(long id, bool confirmed = false, OrderStatus outcome = OrderStatus.Delivered)
    {
        var order = service.State.Orders.FirstOrDefault(o => o.Id == id);
        if (order == null) return NotFound();
        if (User.IsInRole(AppRoles.Driver) && order.DriverId != Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)) return NotFound();
        lock (order)
        {
            if (!confirmed || order.Status != OrderStatus.OutForDelivery || outcome is not (OrderStatus.Delivered or OrderStatus.Returned)) return BadRequest();
            order.Status = outcome; order.UpdatedAt = DateTime.UtcNow;
            foreach (var usage in service.State.CouponUsages.Where(u => u.OrderId == id && u.State != CouponUsageStates.Released))
            { usage.State = outcome == OrderStatus.Delivered ? CouponUsageStates.Used : CouponUsageStates.Released; usage.UpdatedAt = DateTime.UtcNow; }
            service.Save();
        }
        return Details(id);
    }
    private IActionResult Details(long id) => RedirectToAction("Order", "Dashboard", new { area = User.FindFirstValue(ClaimTypes.Role), id });
}


//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Enums;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;
//using System.Security.Claims;
//namespace Pharmacy.Web.Controllers;

//[Authorize(Roles=AppRoles.Admin+","+AppRoles.Pharmacist+","+AppRoles.Driver),AutoValidateAntiforgeryToken]
//public sealed class DeliveryController(IPharmacyUiService service,DevelopmentAccounts accounts):Controller
//{
//    [HttpPost,Authorize(Roles=AppRoles.Admin+","+AppRoles.Pharmacist)]
//    public IActionResult Assign(long id,Guid driverId)
//    {
//        var order=service.State.Orders.FirstOrDefault(o=>o.Id==id);
//        if(order==null)return NotFound();
//        lock(order)
//        {
//            var driver=accounts.Find(driverId);
//            if(order.Status!=OrderStatus.Preparing||driver is not {IsActive:true,Role:AppRoles.Driver})return BadRequest();
//            // One development command; production requires a transaction and atomic state check.
//            order.DriverId=driverId;
//            order.Status=OrderStatus.OutForDelivery;
//            order.UpdatedAt=DateTime.UtcNow;
//            service.Save();
//        }
//        return Details(id);
//    }
//    [HttpPost]
//    public IActionResult Complete(long id,bool confirmed=false,OrderStatus outcome=OrderStatus.Delivered)
//    {
//        var order=service.State.Orders.FirstOrDefault(o=>o.Id==id);
//        if(order==null)return NotFound();
//        if(User.IsInRole(AppRoles.Driver)&&order.DriverId!=Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!))return NotFound();
//        lock(order)
//        {
//            if(!confirmed||order.Status!=OrderStatus.OutForDelivery||outcome is not (OrderStatus.Delivered or OrderStatus.Returned))return BadRequest();
//            order.Status=outcome;order.UpdatedAt=DateTime.UtcNow;
//            foreach(var usage in service.State.CouponUsages.Where(u=>u.OrderId==id&&u.State!=CouponUsageStates.Released))
//            {usage.State=outcome==OrderStatus.Delivered?CouponUsageStates.Used:CouponUsageStates.Released;usage.UpdatedAt=DateTime.UtcNow;}
//            service.Save();
//        }
//        return Details(id);
//    }
//    private IActionResult Details(long id)=>RedirectToAction("Order","Dashboard",new{area=User.FindFirstValue(ClaimTypes.Role),id});
//}
