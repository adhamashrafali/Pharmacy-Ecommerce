using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

public sealed class ProductImagesController(IImageService images) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Image(long productId, long imageId, CancellationToken cancellationToken)
    {
        try
        {
            var actor = CurrentActorOrNull();
            var content = await images.ReadProductAsync(actor, productId, imageId, cancellationToken);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";
            return File(content.Content, content.ContentType);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound || ex.Error == BusinessError.Forbidden)
        {
            return NotFound();
        }
        catch (BusinessException)
        {
            return NotFound();
        }
    }

    private ActorDto? CurrentActorOrNull()
    {
        var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        if (!Guid.TryParse(idStr, out var id) || id == Guid.Empty || string.IsNullOrWhiteSpace(role))
            return null;
        return new ActorDto(id, role);
    }
}
