using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;

public sealed class ProductImagesController(IPharmacyUiService demo, IImageService images, IHostEnvironment environment, DevelopmentAccounts? demoAccounts = null) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Image(long productId, long imageId, CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "private, no-store";
        if (demoAccounts is not null) return MockImage(productId, imageId);            // database-free development accounts
        try
        {
            var result = await images.ReadProductAsync(ActorOrNull(), productId, imageId, cancellationToken);
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(result.Content, result.ContentType);
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden)
        {
            // Development products still come from the shared mock fixtures when the database has no such image.
            return environment.IsDevelopment() ? MockImage(productId, imageId) : NotFound();
        }
    }

    private IActionResult MockImage(long productId, long imageId)
    {
        var product = demo.State.Products.FirstOrDefault(p => p.Id == productId);
        if (product == null || (!product.IsActive && !User.IsInRole(AppRoles.Admin)) || product.Image?.Id != imageId) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(product.Image.Bytes, product.Image.ContentType);
    }

    private ActorDto? ActorOrNull() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && User.FindFirstValue(ClaimTypes.Role) is string role ? new ActorDto(id, role) : null;
}
