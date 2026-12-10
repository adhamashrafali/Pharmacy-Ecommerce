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
public sealed class OrderImagesController(IImageService images) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Prescription(long orderId, long imageId, CancellationToken cancellationToken)
    {
        try { return Render(await images.ReadPrescriptionAsync(User.ToActor(), orderId, imageId, cancellationToken)); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            return NotFound();
        }
    }

    [HttpGet, ActionName("Request")]
    public async Task<IActionResult> ProductRequestImage(long requestId, long imageId, CancellationToken cancellationToken)
    {
        try { return Render(await images.ReadRequestAsync(User.ToActor(), requestId, imageId, cancellationToken)); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            return NotFound();
        }
    }

    private IActionResult Render(ImageContentDto image)
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(image.Content, image.ContentType);
    }
}
