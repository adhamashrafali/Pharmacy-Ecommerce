using Microsoft.AspNetCore.Mvc;
using Pharmacy.Web.Services;
namespace Pharmacy.Web.Controllers;
public sealed class ProductImagesController(IPharmacyUiService service):Controller
{
    public IActionResult Image(long productId,long imageId)
    {
        var product=service.State.Products.FirstOrDefault(p=>p.Id==productId);
        if(product==null||(!product.IsActive&&!User.IsInRole("Admin"))||product.Image?.Id!=imageId)return NotFound();
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return File(product.Image.Bytes,product.Image.ContentType);
    }
}
