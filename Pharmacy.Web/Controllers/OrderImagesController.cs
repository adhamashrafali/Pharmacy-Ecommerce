using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

[Authorize(Roles=AppRoles.Customer+","+AppRoles.Admin+","+AppRoles.Pharmacist)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class OrderImagesController(IPharmacyUiService service):Controller
{
    private bool CanRead(OrderVm order)=>User.IsInRole(AppRoles.Admin)||User.IsInRole(AppRoles.Pharmacist)||order.CustomerId==Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public IActionResult Prescription(long orderId,long imageId)
    {
        var order=service.State.Orders.FirstOrDefault(o=>o.Id==orderId);
        return order!=null&&CanRead(order)?Render(order.PrescriptionImages.FirstOrDefault(i=>i.Id==imageId)):NotFound();
    }
    [ActionName("Request")] public IActionResult ProductRequestImage(long requestId,long imageId)
    {
        var request=service.State.Requests.FirstOrDefault(r=>r.Id==requestId);
        var order=service.State.Orders.FirstOrDefault(o=>o.Id==request?.OrderId);
        return order!=null&&CanRead(order)?Render(request!.Images.FirstOrDefault(i=>i.Id==imageId)):NotFound();
    }
    private IActionResult Render(UploadPreviewVm? image)
    {
        if(image==null)return NotFound();Response.Headers["X-Content-Type-Options"]="nosniff";return File(image.Bytes,image.ContentType);
    }
}
