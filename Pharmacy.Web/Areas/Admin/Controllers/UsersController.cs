using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles=AppRoles.Admin),AutoValidateAntiforgeryToken]
public sealed class UsersController(DevelopmentAccounts accounts,IPharmacyUiService pharmacy,UiText ui):Controller
{
    private static bool Managed(string role)=>role is AppRoles.Customer or AppRoles.Pharmacist or AppRoles.Driver;
    public IActionResult Index(string role=AppRoles.Customer)=>Managed(role)?View(new UserListVm(role,accounts.List(role))):NotFound();
    public IActionResult Details(Guid id)
    {
        var user=accounts.Find(id);if(user==null||!Managed(user.Role))return NotFound();
        return View(new UserDetailsVm(user,pharmacy.State.Orders.Where(o=>o.CustomerId==id||o.DriverId==id||o.ReviewedBy==id).ToList(),pharmacy.State.Addresses.Where(a=>a.CustomerId==id).ToList()));
    }
    public IActionResult Create()=>View(new StaffCreateVm());
    [HttpPost] public IActionResult Create(StaffCreateVm model)
    {
        if(model.Role is not (AppRoles.Pharmacist or AppRoles.Driver))ModelState.AddModelError("Role",ui.T("اختر صيدلياً أو سائقاً","Choose Pharmacist or Driver"));
        if(!ModelState.IsValid)return View(model);
        var id=accounts.Add(model,model.Role);
        if(id==null){ModelState.AddModelError("Email",ui.T("البريد مستخدم بالفعل","Email already exists"));return View(model);}
        return RedirectToAction(nameof(Details),new{id});
    }
    public IActionResult Edit(Guid id)
    {
        var u=accounts.Find(id);if(u==null||!Managed(u.Role))return NotFound();
        return View(new UserEditVm{Id=id,FirstName=u.FirstName,LastName=u.LastName,Email=u.Email,PhoneNumber=u.PhoneNumber});
    }
    [HttpPost] public IActionResult Edit(UserEditVm model)
    {
        var u=accounts.Find(model.Id);if(u==null||!Managed(u.Role))return NotFound();
        if(!ModelState.IsValid)return View(model);
        if(!accounts.Edit(model)){ModelState.AddModelError("Email",ui.T("تعذر حفظ الحساب. تحقق من البريد.","Unable to save account. Check email."));return View(model);}
        return RedirectToAction(nameof(Details),new{id=model.Id});
    }
    [HttpPost] public IActionResult SetActive(Guid id,bool active)
    {
        if(!accounts.SetActive(id,active))return BadRequest();
        return RedirectToAction(nameof(Details),new{id});
    }
}
