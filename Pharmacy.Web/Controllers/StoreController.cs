using Microsoft.AspNetCore.Authorization;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Controllers;

[AutoValidateAntiforgeryToken]
public class StoreController(IPharmacyUiService service, UiText ui) : Controller
{
    public IActionResult Index(string? q, int? category, int? brandId, string sort="featured", bool available=false, int page=1)
    {
        var products=service.State.Products.Where(p=>p.IsActive);
        if(!string.IsNullOrWhiteSpace(q)) products=products.Where(p=>p.NameAr.Contains(q,StringComparison.OrdinalIgnoreCase)||p.NameEn.Contains(q,StringComparison.OrdinalIgnoreCase));
        if(category.HasValue) products=products.Where(p=>p.CategoryIds.Contains(category.Value));
        if(brandId.HasValue) products=products.Where(p=>p.BrandId==brandId);
        if(available) products=products.Where(p=>p.IsAvailable);
        products=sort switch {"price"=>products.OrderBy(p=>p.Price),"price-desc"=>products.OrderByDescending(p=>p.Price),"name"=>products.OrderBy(p=>ui.T(p.NameAr,p.NameEn)),_=>products.OrderBy(p=>p.Id)};
        var count=products.Count(); page=Math.Clamp(page,1,Math.Max(1,(int)Math.Ceiling(count/8m)));
        return View(new CatalogVm{Products=products.Skip((page-1)*8).Take(8).ToList(),Q=q,Category=category,BrandId=brandId,Sort=sort,Available=available,Page=page,Total=count});
    }
    public IActionResult Details(long id) {var p=service.State.Products.FirstOrDefault(p=>p.Id==id&&p.IsActive); return p==null?NotFound():View(p);}
    public IActionResult Cart()=>View(service.Cart());
    [Authorize(Roles=AppRoles.Customer)] public IActionResult Wishlist()=>View(service.State.Products.Where(p=>p.IsActive&&service.State.Wishlist.Contains(p.Id)).ToList());
    [HttpPost,Authorize(Roles=AppRoles.Customer)] public IActionResult Add(long id,int quantity=1,string? returnUrl=null)
    {
        var p=service.State.Products.FirstOrDefault(p=>p.Id==id&&p.IsActive&&p.IsAvailable);
        if(p==null||quantity<1||quantity>p.MaxOrderQuantity) return BadRequest();
        service.State.Cart.TryGetValue(id,out var current);
        service.State.Cart[id]=(int)Math.Min(p.MaxOrderQuantity??int.MaxValue,(long)current+quantity); service.Save();
        TempData["Message"]=ui.T("تمت إضافة المنتج إلى السلة","Product added to your cart");
        return LocalRedirect(Url.IsLocalUrl(returnUrl)?returnUrl!:"/Store/Cart");
    }
    [HttpPost,Authorize(Roles=AppRoles.Customer)] public IActionResult Update(long id,int quantity)
    {
        var p=service.State.Products.FirstOrDefault(p=>p.Id==id);
        if(p==null||quantity<0||quantity>p.MaxOrderQuantity) return BadRequest();
        if(quantity==0) service.State.Cart.Remove(id); else if(p.IsAvailable&&p.IsActive) service.State.Cart[id]=quantity;
        service.Save(); return RedirectToAction(nameof(Cart));
    }
    [HttpPost,Authorize(Roles=AppRoles.Customer)] public IActionResult Wish(long id,string? returnUrl=null)
    {
        if(!service.State.Products.Any(p=>p.Id==id&&p.IsActive)) return NotFound();
        if(!service.State.Wishlist.Remove(id)) service.State.Wishlist.Add(id); service.Save();
        return LocalRedirect(Url.IsLocalUrl(returnUrl)?returnUrl!:"/Store/Wishlist");
    }
    [HttpPost] public IActionResult Language(string language,string? returnUrl)
    {
        Response.Cookies.Append("pharma-language",language=="en"?"en":"ar",new CookieOptions{HttpOnly=true,SameSite=SameSiteMode.Lax,IsEssential=true,MaxAge=TimeSpan.FromDays(365)});
        return LocalRedirect(Url.IsLocalUrl(returnUrl)?returnUrl!:"/");
    }
}
