using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

// Inherited by the two role-authorized Area controllers; no standalone route.
public abstract class OrderEditorControllerBase(IPharmacyUiService service,DevelopmentOrderWorkflows workflow):Controller
{
    protected IPharmacyUiService UiService => service;
    protected DevelopmentOrderWorkflows Workflow => workflow;
    private const string EditorView="~/Views/Shared/OrderEditor.cshtml";
    [HttpGet] public IActionResult Review(long id)
    {
        var order=service.State.Orders.FirstOrDefault(o=>o.Id==id);if(order==null)return NotFound();
        if(order.Status!=OrderStatus.PendingReview)return RedirectToAction("Order",new{id});
        return View(EditorView,workflow.Review(order));
    }
    [HttpPost] public IActionResult Review(OrderReviewVm model,string command)
    {
        var order=service.State.Orders.FirstOrDefault(o=>o.Id==model.Id);if(order==null)return NotFound();
        lock(order)
        {
        if(order.Status!=OrderStatus.PendingReview)return BadRequest();
        model.Order=order;model.Catalog=service.State.Products;model.Zones=service.State.Zones;
        if(command is not ("quote" or "calculate" or "save" or "approve"))return BadRequest();
        if(ModelState.IsValid){model.Calculation=workflow.Calculate(order,model);foreach(var error in model.Calculation.Errors)ModelState.AddModelError("",error);}
        if(command=="approve"&&model.Calculation is {CancelRequired:false,Lines.Count:0})
            ModelState.AddModelError("","Cannot approve an empty order / لا يمكن اعتماد طلب فارغ");
        if(command=="quote")return Json(new{
            errors=ModelState.Values.SelectMany(v=>v.Errors).Select(e=>string.IsNullOrEmpty(e.ErrorMessage)?"Invalid input / بيانات غير صالحة":e.ErrorMessage),
            subtotal=model.Calculation?.Subtotal,discount=model.Calculation?.CouponDiscount,delivery=model.Calculation?.DeliveryFee,total=model.Calculation?.Total,
            cancelRequired=model.Calculation?.CancelRequired??false,
            lines=model.Calculation?.Lines.Select(l=>new{productId=l.Product.Id,quantity=l.Quantity,total=l.Total})});
        if(command is "approve" or "save" && ModelState.IsValid && model.Calculation!=null)
        {
            if(command=="approve")workflow.Approve(order,model,model.Calculation,Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!));
            else workflow.SaveReview(order,model,model.Calculation);
            TempData["Message"]="Order updated / تم تحديث الطلب";
            return RedirectToAction(command=="save"&&order.Status==OrderStatus.PendingReview?nameof(Review):"Order",new{id=order.Id});
        }
        return View(EditorView,model);
        }
    }
    [HttpPost] public IActionResult Reject(CancelOrderVm model)
    {
        var order=service.State.Orders.FirstOrDefault(o=>o.Id==model.Id);if(order==null)return NotFound();
        lock(order)
        {
        if(!ModelState.IsValid||string.IsNullOrWhiteSpace(model.Reason)||order.Status!=OrderStatus.PendingReview)return BadRequest();
        workflow.Cancel(order,model.Reason,Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!));return RedirectToAction("Order",new{id=order.Id});
        }
    }
}

