using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;

public sealed class ProductImagesController(IImageService images) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Image(long productId, long imageId, CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "private, no-store";
        try
        {
            var result = await images.ReadProductAsync(ActorOrNull(), productId, imageId, cancellationToken);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(result.Content, result.ContentType);
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            return NotFound();
        }
    }

    private ActorDto? ActorOrNull() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && User.FindFirstValue(ClaimTypes.Role) is string role ? new ActorDto(id, role) : null;
}
