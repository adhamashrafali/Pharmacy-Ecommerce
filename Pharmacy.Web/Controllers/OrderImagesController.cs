using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;

// Private attachments: only the owning Customer, Admin and Pharmacist can open them. Drivers and guests never can.
[Authorize(Roles = AppRoles.Customer + "," + AppRoles.Admin + "," + AppRoles.Pharmacist)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OrderImagesController(IPharmacyUiService demo, IImageService images, IHostEnvironment environment, DevelopmentAccounts? demoAccounts = null) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Prescription(long orderId, long imageId, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return MockPrescription(orderId, imageId);       // database-free development accounts
        try { return Render(await images.ReadPrescriptionAsync(User.ToActor(), orderId, imageId, cancellationToken)); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            // Development still has mock-state orders from the shared fixtures that are not in the database.
            return environment.IsDevelopment() ? MockPrescription(orderId, imageId) : NotFound();
        }
    }

    [HttpGet, ActionName("Request")]
    public async Task<IActionResult> ProductRequestImage(long requestId, long imageId, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return MockRequest(requestId, imageId);
        try { return Render(await images.ReadRequestAsync(User.ToActor(), requestId, imageId, cancellationToken)); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            return environment.IsDevelopment() ? MockRequest(requestId, imageId) : NotFound();
        }
    }

    private IActionResult MockPrescription(long orderId, long imageId)
    {
        var order = demo.State.Orders.FirstOrDefault(o => o.Id == orderId);
        return order is not null && CanRead(order) ? Render(order.PrescriptionImages.FirstOrDefault(i => i.Id == imageId)) : NotFound();
    }

    private IActionResult MockRequest(long requestId, long imageId)
    {
        var request = demo.State.Requests.FirstOrDefault(r => r.Id == requestId);
        var order = demo.State.Orders.FirstOrDefault(o => o.Id == request?.OrderId);
        return order is not null && CanRead(order) ? Render(request!.Images.FirstOrDefault(i => i.Id == imageId)) : NotFound();
    }

    private bool CanRead(OrderVm order) => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Pharmacist) || order.CustomerId == Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private IActionResult Render(UploadPreviewVm? image)
    {
        if (image is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Bytes, image.ContentType);
    }

    private IActionResult Render(ImageContentDto image)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Content, image.ContentType);
    }
}



////using Microsoft.AspNetCore.Authorization;
////using Microsoft.AspNetCore.Mvc;
////using Pharmacy.DAL.Entities;
////using Pharmacy.Web.Models;
////using Pharmacy.Web.Services;
////using System.Security.Claims;

////namespace Pharmacy.Web.Controllers;

////[Authorize(Roles=AppRoles.Customer+","+AppRoles.Admin+","+AppRoles.Pharmacist)]
////[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
////public sealed class OrderImagesController(IPharmacyUiService service):Controller
////{
////    private bool CanRead(OrderVm order)=>User.IsInRole(AppRoles.Admin)||User.IsInRole(AppRoles.Pharmacist)||order.CustomerId==Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
////    public IActionResult Prescription(long orderId,long imageId)
////    {
////        var order=service.State.Orders.FirstOrDefault(o=>o.Id==orderId);
////        return order!=null&&CanRead(order)?Render(order.PrescriptionImages.FirstOrDefault(i=>i.Id==imageId)):NotFound();
////    }
////    [ActionName("Request")] public IActionResult ProductRequestImage(long requestId,long imageId)
////    {
////        var request=service.State.Requests.FirstOrDefault(r=>r.Id==requestId);
////        var order=service.State.Orders.FirstOrDefault(o=>o.Id==request?.OrderId);
////        return order!=null&&CanRead(order)?Render(request!.Images.FirstOrDefault(i=>i.Id==imageId)):NotFound();
////    }
////    private IActionResult Render(UploadPreviewVm? image)
////    {
////        if(image==null)return NotFound();Response.Headers["X-Content-Type-Options"]="nosniff";return File(image.Bytes,image.ContentType);
////    }
////}
//using System.Security.Claims;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Entities;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;

//namespace Pharmacy.Web.Controllers;

//[Authorize(Roles = AppRoles.Customer + "," + AppRoles.Admin + "," + AppRoles.Pharmacist)]
//[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
//public sealed class OrderImagesController(IPharmacyUiService demo, IImageService images, IHostEnvironment environment) : Controller
//{
//    [HttpGet]
//    public async Task<IActionResult> Prescription(long orderId, long imageId, CancellationToken cancellationToken)
//    {
//        if (environment.IsDevelopment())
//        {
//            var order = demo.State.Orders.FirstOrDefault(o => o.Id == orderId);
//            return order is not null && CanRead(order) ? Render(order.PrescriptionImages.FirstOrDefault(i => i.Id == imageId)) : NotFound();
//        }
//        try { return Render(await images.ReadPrescriptionAsync(Actor(), orderId, imageId, cancellationToken)); }
//        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden) { return NotFound(); }
//    }

//    [HttpGet, ActionName("Request")]
//    public async Task<IActionResult> ProductRequestImage(long requestId, long imageId, CancellationToken cancellationToken)
//    {
//        if (environment.IsDevelopment())
//        {
//            var request = demo.State.Requests.FirstOrDefault(r => r.Id == requestId);
//            var order = demo.State.Orders.FirstOrDefault(o => o.Id == request?.OrderId);
//            return order is not null && CanRead(order) ? Render(request!.Images.FirstOrDefault(i => i.Id == imageId)) : NotFound();
//        }
//        try { return Render(await images.ReadRequestAsync(Actor(), requestId, imageId, cancellationToken)); }
//        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden) { return NotFound(); }
//    }

//    private bool CanRead(OrderVm order) => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Pharmacist) || order.CustomerId == Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
//    private IActionResult Render(UploadPreviewVm? image)
//    {
//        if (image is null) return NotFound();
//        Response.Headers["X-Content-Type-Options"] = "nosniff";
//        Response.Headers.CacheControl = "private, no-store";
//        return File(image.Bytes, image.ContentType);
//    }
//    private IActionResult Render(ImageContentDto image)
//    {
//        Response.Headers["X-Content-Type-Options"] = "nosniff";
//        Response.Headers.CacheControl = "private, no-store";
//        return File(image.Content, image.ContentType);
//    }
//    private ActorDto Actor() => new(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), User.FindFirstValue(ClaimTypes.Role)!);
//}