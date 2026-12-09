using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

[Authorize(Roles = AppRoles.Customer), AutoValidateAntiforgeryToken]
public sealed class CheckoutController(IPharmacyUiService service, DevelopmentOrderWorkflows workflow, UiText ui, DevelopmentAccounts? demoAccounts = null) : Controller
{
    private Guid CustomerId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string KeyName(OrderType type) => "checkout-" + type;
    private void Populate(OrderSubmissionVm model, OrderType type)
    {
        model.OrderType = type; model.Cart = service.Cart(); model.Addresses = service.State.Addresses.Where(a => a.CustomerId == CustomerId).ToList();
    }
    private IActionResult Start(OrderType type)
    {
        if (type == OrderType.Normal && service.Cart().Lines.Count == 0) return RedirectToAction("Cart", "Store");
        var model = new OrderSubmissionVm { Key = Guid.NewGuid().ToString() }; Populate(model, type);
        model.AddressId = model.Addresses.FirstOrDefault(a => a.IsDefault)?.Id ?? model.Addresses.FirstOrDefault()?.Id ?? 0;
        HttpContext.Session.SetString(KeyName(type), model.Key); return View("Index", model);
    }
    [HttpGet] public IActionResult Index() => Start(OrderType.Normal);
    [HttpGet] public IActionResult Prescription() => Start(OrderType.Prescription);
    // Manual product requests are real (database-backed) unless the database-free development accounts are enabled.
    [HttpGet] public IActionResult RequestProduct() => demoAccounts is null ? RedirectToAction("Request", "Account") : Start(OrderType.Manual);
    [HttpPost, RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone] public Task<IActionResult> Index(OrderSubmissionVm model) => Submit(model, OrderType.Normal);
    [HttpPost, RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone] public Task<IActionResult> Prescription(OrderSubmissionVm model) => Submit(model, OrderType.Prescription);
    [HttpPost, RequestSizeLimit(30_000_000), Pharmacy.Web.Filters.RequireVerifiedPhone] public Task<IActionResult> RequestProduct(OrderSubmissionVm model) => demoAccounts is null ? Task.FromResult<IActionResult>(RedirectToAction("Request", "Account")) : Submit(model, OrderType.Manual);
    private async Task<IActionResult> Submit(OrderSubmissionVm model, OrderType type)
    {
        Populate(model, type);
        if (string.IsNullOrWhiteSpace(model.Key) || model.Key != HttpContext.Session.GetString(KeyName(type))) return BadRequest();
        var address = model.Addresses.FirstOrDefault(a => a.Id == model.AddressId);
        if (address == null) ModelState.AddModelError("AddressId", ui.T("اختر عنواناً محفوظاً", "Select a saved address"));
        else if (address.Latitude is not (>= -90 and <= 90) || address.Longitude is not (>= -180 and <= 180)) ModelState.AddModelError("AddressId", ui.T("حدد موقع العنوان على الخريطة", "Select the address location on the map"));
        else if (!service.State.Zones.Any(z => z.Id == address.ZoneId && z.IsActive)) ModelState.AddModelError("AddressId", ui.T("منطقة التوصيل غير متاحة", "Delivery zone unavailable"));
        if (!Enum.IsDefined(model.UnavailablePolicy)) ModelState.AddModelError("UnavailablePolicy", "Invalid policy");
        if (type == OrderType.Normal && (model.Cart.Lines.Count == 0 || model.Cart.Lines.Any(l => !l.Product.IsActive || !l.Product.IsAvailable || l.Quantity > l.Product.MaxOrderQuantity)))
            ModelState.AddModelError("", ui.T("راجع المنتجات المتوفرة والكميات في السلة", "Check available products and quantities in your cart"));
        if (type == OrderType.Normal && model.Images.Count > 0) ModelState.AddModelError("Images", ui.T("استخدم صفحة رفع الوصفة", "Use the dedicated prescription page"));
        if (type == OrderType.Prescription && model.Images.Count == 0) ModelState.AddModelError("Images", ui.T("أرفق صورة وصفة واحدة على الأقل", "Attach at least one prescription image"));
        if (type == OrderType.Manual && string.IsNullOrWhiteSpace(model.Description) && model.Images.Count == 0) ModelState.AddModelError("Description", ui.T("أدخل وصفاً أو أرفق صورة للمنتج", "Enter a description or attach a product image"));
        if (!string.IsNullOrWhiteSpace(model.Coupon) && workflow.CouponError(workflow.Coupon(model.Coupon), CustomerId, type == OrderType.Normal ? model.Cart.Total : null) is string error) ModelState.AddModelError("Coupon", error);
        var images = new List<UploadPreviewVm>();
        if (model.Images.Count > 5) ModelState.AddModelError("Images", ui.T("الحد الأقصى خمس صور", "Maximum five images"));
        else foreach (var image in model.Images)
        {
            if (image.Length == 0 || image.Length > 5 * 1024 * 1024 || !new[] { "image/png", "image/jpeg" }.Contains(image.ContentType)) { ModelState.AddModelError("Images", ui.T("استخدم صور PNG أو JPEG حتى 5 ميجابايت", "Use PNG or JPEG images up to 5 MB")); continue; }
            using var buffer = new MemoryStream(); await image.CopyToAsync(buffer); var bytes = buffer.ToArray();
            var valid = image.ContentType == "image/png" ? bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) : bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 });
            if (!valid) { ModelState.AddModelError("Images", ui.T("ملف الصورة غير صالح", "Invalid image file")); continue; }
            images.Add(new UploadPreviewVm { Name = Path.GetFileName(image.FileName), ContentType = image.ContentType, Bytes = bytes });
        }
        if (!ModelState.IsValid) return View("Index", model);
        var order = workflow.Submit(model, CustomerId, type, images); HttpContext.Session.Remove(KeyName(type));
        TempData["Message"] = ui.T("تم إرسال الطلب لمراجعة الصيدلي", "Order submitted for pharmacist review");
        return RedirectToAction("Order", "Account", new { id = order.Id });
    }
}


//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Enums;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;
//using System.Security.Claims;

//namespace Pharmacy.Web.Controllers;
//[Authorize(Roles=AppRoles.Customer),AutoValidateAntiforgeryToken]
//public sealed class CheckoutController(IPharmacyUiService service,DevelopmentOrderWorkflows workflow,UiText ui):Controller
//{
//    private Guid CustomerId=>Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
//    private string KeyName(OrderType type)=>"checkout-"+type;
//    private void Populate(OrderSubmissionVm model,OrderType type)
//    {
//        model.OrderType=type;model.Cart=service.Cart();model.Addresses=service.State.Addresses.Where(a=>a.CustomerId==CustomerId).ToList();
//    }
//    private IActionResult Start(OrderType type)
//    {
//        if(type==OrderType.Normal&&service.Cart().Lines.Count==0)return RedirectToAction("Cart","Store");
//        var model=new OrderSubmissionVm{Key=Guid.NewGuid().ToString()};Populate(model,type);
//        model.AddressId=model.Addresses.FirstOrDefault(a=>a.IsDefault)?.Id??model.Addresses.FirstOrDefault()?.Id??0;
//        HttpContext.Session.SetString(KeyName(type),model.Key);return View("Index",model);
//    }
//    [HttpGet] public IActionResult Index()=>Start(OrderType.Normal);
//    [HttpGet] public IActionResult Prescription()=>Start(OrderType.Prescription);
//    [HttpGet] public IActionResult RequestProduct()=>Start(OrderType.Manual);
//    [HttpPost,RequestSizeLimit(30_000_000)] public Task<IActionResult> Index(OrderSubmissionVm model)=>Submit(model,OrderType.Normal);
//    [HttpPost,RequestSizeLimit(30_000_000)] public Task<IActionResult> Prescription(OrderSubmissionVm model)=>Submit(model,OrderType.Prescription);
//    [HttpPost,RequestSizeLimit(30_000_000)] public Task<IActionResult> RequestProduct(OrderSubmissionVm model)=>Submit(model,OrderType.Manual);
//    private async Task<IActionResult> Submit(OrderSubmissionVm model,OrderType type)
//    {
//        Populate(model,type);
//        if(string.IsNullOrWhiteSpace(model.Key)||model.Key!=HttpContext.Session.GetString(KeyName(type)))return BadRequest();
//        var address=model.Addresses.FirstOrDefault(a=>a.Id==model.AddressId);
//        if(address==null)ModelState.AddModelError("AddressId",ui.T("اختر عنواناً محفوظاً","Select a saved address"));
//        else if(address.Latitude is not (>= -90 and <= 90)||address.Longitude is not (>= -180 and <= 180))ModelState.AddModelError("AddressId",ui.T("حدد موقع العنوان على الخريطة","Select the address location on the map"));
//        else if(!service.State.Zones.Any(z=>z.Id==address.ZoneId&&z.IsActive))ModelState.AddModelError("AddressId",ui.T("منطقة التوصيل غير متاحة","Delivery zone unavailable"));
//        if(!Enum.IsDefined(model.UnavailablePolicy))ModelState.AddModelError("UnavailablePolicy","Invalid policy");
//        if(type==OrderType.Normal&&(model.Cart.Lines.Count==0||model.Cart.Lines.Any(l=>!l.Product.IsActive||!l.Product.IsAvailable||l.Quantity>l.Product.MaxOrderQuantity)))
//            ModelState.AddModelError("",ui.T("راجع المنتجات المتوفرة والكميات في السلة","Check available products and quantities in your cart"));
//        if(type==OrderType.Normal&&model.Images.Count>0)ModelState.AddModelError("Images",ui.T("استخدم صفحة رفع الوصفة","Use the dedicated prescription page"));
//        if(type==OrderType.Prescription&&model.Images.Count==0)ModelState.AddModelError("Images",ui.T("أرفق صورة وصفة واحدة على الأقل","Attach at least one prescription image"));
//        if(type==OrderType.Manual&&string.IsNullOrWhiteSpace(model.Description)&&model.Images.Count==0)ModelState.AddModelError("Description",ui.T("أدخل وصفاً أو أرفق صورة للمنتج","Enter a description or attach a product image"));
//        if(!string.IsNullOrWhiteSpace(model.Coupon)&&workflow.CouponError(workflow.Coupon(model.Coupon),CustomerId,type==OrderType.Normal?model.Cart.Total:null) is string error)ModelState.AddModelError("Coupon",error);
//        var images=new List<UploadPreviewVm>();
//        if(model.Images.Count>5)ModelState.AddModelError("Images",ui.T("الحد الأقصى خمس صور","Maximum five images"));
//        else foreach(var image in model.Images)
//        {
//            if(image.Length==0||image.Length>5*1024*1024||!new[]{"image/png","image/jpeg"}.Contains(image.ContentType)){ModelState.AddModelError("Images",ui.T("استخدم صور PNG أو JPEG حتى 5 ميجابايت","Use PNG or JPEG images up to 5 MB"));continue;}
//            using var buffer=new MemoryStream();await image.CopyToAsync(buffer);var bytes=buffer.ToArray();
//            var valid=image.ContentType=="image/png"?bytes.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}):bytes.AsSpan().StartsWith(new byte[]{255,216,255});
//            if(!valid){ModelState.AddModelError("Images",ui.T("ملف الصورة غير صالح","Invalid image file"));continue;}
//            images.Add(new UploadPreviewVm{Name=Path.GetFileName(image.FileName),ContentType=image.ContentType,Bytes=bytes});
//        }
//        if(!ModelState.IsValid)return View("Index",model);
//        var order=workflow.Submit(model,CustomerId,type,images);HttpContext.Session.Remove(KeyName(type));
//        TempData["Message"]=ui.T("تم إرسال الطلب لمراجعة الصيدلي","Order submitted for pharmacist review");
//        return RedirectToAction("Order","Account",new{id=order.Id});
//    }
//}
