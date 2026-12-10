using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;
namespace Pharmacy.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = AppRoles.Admin), AutoValidateAntiforgeryToken]
public sealed class DashboardController(IPharmacyUiService service, UiText ui, IDriverDirectory drivers, DevelopmentOrderWorkflows workflow) : Pharmacy.Web.Controllers.OrderEditorControllerBase(service, workflow)
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken) => View(new DashboardVm(AppRoles.Admin, UiService.State.Orders.ToList(), UiService.State.Products, UiService.State.Requests) { Drivers = (await drivers.ActiveDriversAsync(User, cancellationToken)).ToList() });
    public IActionResult Order(long id)
    {
        var order = UiService.State.Orders.FirstOrDefault(o => o.Id == id);
        if (order == null) return NotFound();
        ViewData["StaffRole"] = AppRoles.Admin; ViewData["DriverDelivery"] = false;
        return View("~/Views/Account/Order.cshtml", order);
    }
    public IActionResult Products() => View(UiService.State.Products);
    public IActionResult Product(long? id) { var p = UiService.State.Products.FirstOrDefault(p => p.Id == id); return id.HasValue && p == null ? NotFound() : View(p ?? new ProductVm()); }
    [HttpPost, RequestSizeLimit(6_000_000)]
    public async Task<IActionResult> Product(ProductVm model)
    {
        var existing = UiService.State.Products.FirstOrDefault(p => p.Id == model.Id);
        if (model.Id != 0 && existing == null) return NotFound();
        model.CategoryIds = model.CategoryIds.Distinct().ToList();
        if (model.CategoryIds.Any(id => !UiService.State.Categories.Any(c => c.Id == id))) ModelState.AddModelError("CategoryIds", ui.T("اختر أقساماً صالحة", "Select valid categories"));
        if (model.BrandId.HasValue && !UiService.State.Brands.Any(b => b.Id == model.BrandId)) ModelState.AddModelError("BrandId", ui.T("اختر علامة تجارية صالحة", "Select a valid brand"));
        model.Image = existing?.Image;
        UploadPreviewVm? image = null;
        if (model.ImageUpload != null)
        { image = await DevelopmentUiImages.Read(model.ImageUpload); if (image == null) ModelState.AddModelError("ImageUpload", "Use a valid PNG/JPEG up to 5 MB / استخدم صورة صالحة حتى 5 ميجابايت"); }
        if (!ModelState.IsValid) return View(model);
        if (existing != null) { model.Color = existing.Color; model.Pack = existing.Pack; }
        else model.Id = UiService.State.Products.Select(p => p.Id).DefaultIfEmpty().Max() + 1;
        if (model.RemoveImage) model.Image = null;
        if (image != null) { DevelopmentUiImages.Assign(image, "products"); model.Image = image; }
        model.ImageUpload = null; model.RemoveImage = false;
        UiService.State.Products.RemoveAll(p => p.Id == model.Id); UiService.State.Products.Add(model); UiService.Save(); return RedirectToAction(nameof(Products));
    }
    public IActionResult Manage(string section = "Categories") => section is "Categories" or "Brands" or "DeliveryZones" or "Coupons" ? View(new ManagementVm(section)) : NotFound();
    [HttpPost]
    public IActionResult SaveBrand(BrandVm model)
    {
        model.Name = (model.Name ?? "").Trim();
        if (UiService.State.Brands.Any(b => b.Id != model.Id && b.Name.Equals(model.Name, StringComparison.OrdinalIgnoreCase))) ModelState.AddModelError("Name", "Brand name already exists / الاسم مستخدم");
        if (!ModelState.IsValid) return View("Manage", new ManagementVm("Brands"));
        var rows = UiService.State.Brands; if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Brands" });
    }
    [HttpPost]
    public IActionResult SaveCategory(CategoryVm model)
    {
        if (!ModelState.IsValid) return View("Manage", new ManagementVm("Categories"));
        var rows = UiService.State.Categories; var previous = rows.FirstOrDefault(r => r.Id == model.Id);
        if (model.Id != 0 && previous == null) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        model.Symbol = previous?.Symbol ?? "✚"; rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Categories" });
    }
    [HttpPost]
    public IActionResult SaveZone(ZoneVm model)
    {
        if (UiService.State.Zones.Any(z => z.Id != model.Id && (z.NameAr == model.NameAr || z.NameEn == model.NameEn))) ModelState.AddModelError("NameEn", "Zone name already exists / الاسم مستخدم");
        if (!ModelState.IsValid) return View("Manage", new ManagementVm("DeliveryZones"));
        var rows = UiService.State.Zones; if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "DeliveryZones" });
    }
    [HttpPost]
    public IActionResult SaveCoupon(CouponVm model)
    {
        model.Code = (model.Code ?? "").Trim(); var rows = UiService.State.Coupons;
        if (rows.Any(r => r.Id != model.Id && r.Code.Equals(model.Code, StringComparison.OrdinalIgnoreCase))) ModelState.AddModelError("Code", "Coupon code already exists / الكود مستخدم");
        if (model.DiscountType == DiscountType.Percent && model.Value > 100) ModelState.AddModelError("Value", "Percentage cannot exceed 100 / النسبة لا تتجاوز 100");
        if (model.StartsAt > model.EndsAt) ModelState.AddModelError("EndsAt", "End must follow start / راجع تواريخ الصلاحية");
        if (!ModelState.IsValid) return View("Manage", new ManagementVm("Coupons"));
        if (model.Id != 0 && !rows.Any(r => r.Id == model.Id)) return NotFound();
        if (model.Id == 0) model.Id = rows.Select(r => r.Id).DefaultIfEmpty().Max() + 1;
        rows.RemoveAll(r => r.Id == model.Id); rows.Add(model); UiService.Save(); return RedirectToAction(nameof(Manage), new { section = "Coupons" });
    }
    [HttpPost]
    public IActionResult Cancel(CancelOrderVm model)
    {
        var order = UiService.State.Orders.FirstOrDefault(o => o.Id == model.Id); if (order == null) return NotFound();
        lock (order)
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(model.Reason) || order.Status is OrderStatus.Delivered or OrderStatus.Cancelled or OrderStatus.Returned) return BadRequest();
            Workflow.Cancel(order, model.Reason); return RedirectToAction(nameof(Order), new { id = order.Id });
        }
    }
}





//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Enums;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;
//using System.Security.Claims;
//namespace Pharmacy.Web.Areas.Admin.Controllers;
//[Area("Admin"),Authorize(Roles=AppRoles.Admin),AutoValidateAntiforgeryToken]
//public sealed class DashboardController(IPharmacyUiService service,UiText ui,DevelopmentAccounts accounts,DevelopmentOrderWorkflows workflow):Pharmacy.Web.Controllers.OrderEditorControllerBase(service,workflow)
//{
//    public IActionResult Index()=>View(new DashboardVm(AppRoles.Admin,UiService.State.Orders.ToList(),UiService.State.Products,UiService.State.Requests){Drivers=accounts.List(AppRoles.Driver).Where(d=>d.IsActive).ToList()});
//    public IActionResult Order(long id)
//    {
//        var order=UiService.State.Orders.FirstOrDefault(o=>o.Id==id);
//        if(order==null)return NotFound();
//        ViewData["StaffRole"]=AppRoles.Admin; ViewData["DriverDelivery"]=false;
//        return View("~/Views/Account/Order.cshtml",order);
//    }
//    public IActionResult Products()=>View(UiService.State.Products);
//    public IActionResult Product(long? id){var p=UiService.State.Products.FirstOrDefault(p=>p.Id==id);return id.HasValue&&p==null?NotFound():View(p??new ProductVm());}
//    [HttpPost,RequestSizeLimit(6_000_000)] public async Task<IActionResult> Product(ProductVm model)
//    {
//        var existing=UiService.State.Products.FirstOrDefault(p=>p.Id==model.Id);
//        if(model.Id!=0&&existing==null)return NotFound();
//        model.CategoryIds=model.CategoryIds.Distinct().ToList();
//        if(model.CategoryIds.Any(id=>!UiService.State.Categories.Any(c=>c.Id==id)))ModelState.AddModelError("CategoryIds",ui.T("اختر أقساماً صالحة","Select valid categories"));
//        if(model.BrandId.HasValue&&!UiService.State.Brands.Any(b=>b.Id==model.BrandId))ModelState.AddModelError("BrandId",ui.T("اختر علامة تجارية صالحة","Select a valid brand"));
//        model.Image=existing?.Image;
//        UploadPreviewVm? image=null;
//        if(model.ImageUpload!=null)
//        {image=await DevelopmentUiImages.Read(model.ImageUpload);if(image==null)ModelState.AddModelError("ImageUpload","Use a valid PNG/JPEG up to 5 MB / استخدم صورة صالحة حتى 5 ميجابايت");}
//        if(!ModelState.IsValid)return View(model);
//        if(existing!=null){model.Color=existing.Color;model.Pack=existing.Pack;}
//        else model.Id=UiService.State.Products.Select(p=>p.Id).DefaultIfEmpty().Max()+1;
//        if(model.RemoveImage)model.Image=null;
//        if(image!=null){DevelopmentUiImages.Assign(image,"products");model.Image=image;}
//        model.ImageUpload=null;model.RemoveImage=false;
//        UiService.State.Products.RemoveAll(p=>p.Id==model.Id);UiService.State.Products.Add(model);UiService.Save();return RedirectToAction(nameof(Products));
//    }
//    public IActionResult Manage(string section="Categories")=>section is "Categories" or "Brands" or "DeliveryZones" or "Coupons"?View(new ManagementVm(section)):NotFound();
//    [HttpPost] public IActionResult SaveBrand(BrandVm model)
//    {
//        model.Name=(model.Name??"").Trim();
//        if(UiService.State.Brands.Any(b=>b.Id!=model.Id&&b.Name.Equals(model.Name,StringComparison.OrdinalIgnoreCase)))ModelState.AddModelError("Name","Brand name already exists / الاسم مستخدم");
//        if(!ModelState.IsValid)return View("Manage",new ManagementVm("Brands"));
//        var rows=UiService.State.Brands;if(model.Id!=0&&!rows.Any(r=>r.Id==model.Id))return NotFound();
//        if(model.Id==0)model.Id=rows.Select(r=>r.Id).DefaultIfEmpty().Max()+1;
//        rows.RemoveAll(r=>r.Id==model.Id);rows.Add(model);UiService.Save();return RedirectToAction(nameof(Manage),new{section="Brands"});
//    }
//    [HttpPost] public IActionResult SaveCategory(CategoryVm model)
//    {
//        if(!ModelState.IsValid)return View("Manage",new ManagementVm("Categories"));
//        var rows=UiService.State.Categories;var previous=rows.FirstOrDefault(r=>r.Id==model.Id);
//        if(model.Id!=0&&previous==null)return NotFound();
//        if(model.Id==0)model.Id=rows.Select(r=>r.Id).DefaultIfEmpty().Max()+1;
//        model.Symbol=previous?.Symbol??"✚";rows.RemoveAll(r=>r.Id==model.Id);rows.Add(model);UiService.Save();return RedirectToAction(nameof(Manage),new{section="Categories"});
//    }
//    [HttpPost] public IActionResult SaveZone(ZoneVm model)
//    {
//        if(UiService.State.Zones.Any(z=>z.Id!=model.Id&&(z.NameAr==model.NameAr||z.NameEn==model.NameEn)))ModelState.AddModelError("NameEn","Zone name already exists / الاسم مستخدم");
//        if(!ModelState.IsValid)return View("Manage",new ManagementVm("DeliveryZones"));
//        var rows=UiService.State.Zones;if(model.Id!=0&&!rows.Any(r=>r.Id==model.Id))return NotFound();
//        if(model.Id==0)model.Id=rows.Select(r=>r.Id).DefaultIfEmpty().Max()+1;
//        rows.RemoveAll(r=>r.Id==model.Id);rows.Add(model);UiService.Save();return RedirectToAction(nameof(Manage),new{section="DeliveryZones"});
//    }
//    [HttpPost] public IActionResult SaveCoupon(CouponVm model)
//    {
//        model.Code=(model.Code??"").Trim();var rows=UiService.State.Coupons;
//        if(rows.Any(r=>r.Id!=model.Id&&r.Code.Equals(model.Code,StringComparison.OrdinalIgnoreCase)))ModelState.AddModelError("Code","Coupon code already exists / الكود مستخدم");
//        if(model.DiscountType==DiscountType.Percent&&model.Value>100)ModelState.AddModelError("Value","Percentage cannot exceed 100 / النسبة لا تتجاوز 100");
//        if(model.StartsAt>model.EndsAt)ModelState.AddModelError("EndsAt","End must follow start / راجع تواريخ الصلاحية");
//        if(!ModelState.IsValid)return View("Manage",new ManagementVm("Coupons"));
//        if(model.Id!=0&&!rows.Any(r=>r.Id==model.Id))return NotFound();
//        if(model.Id==0)model.Id=rows.Select(r=>r.Id).DefaultIfEmpty().Max()+1;
//        rows.RemoveAll(r=>r.Id==model.Id);rows.Add(model);UiService.Save();return RedirectToAction(nameof(Manage),new{section="Coupons"});
//    }
//    [HttpPost] public IActionResult Cancel(CancelOrderVm model)
//    {
//        var order=UiService.State.Orders.FirstOrDefault(o=>o.Id==model.Id);if(order==null)return NotFound();
//        lock(order)
//        {
//        if(!ModelState.IsValid||string.IsNullOrWhiteSpace(model.Reason)||order.Status is OrderStatus.Delivered or OrderStatus.Cancelled or OrderStatus.Returned)return BadRequest();
//        Workflow.Cancel(order,model.Reason);return RedirectToAction(nameof(Order),new{id=order.Id});
//        }
//    }
//}


