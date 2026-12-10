using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;

namespace Pharmacy.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Policy = AppPolicies.AdminArea), AutoValidateAntiforgeryToken]
public sealed class UsersController(IUserService userService, IPharmacyUiService pharmacy, UiText ui, DevelopmentAccounts? demoAccounts = null) : Controller
{
    private static bool Managed(string role) => role is AppRoles.Customer or AppRoles.Pharmacist or AppRoles.Driver;
    private ActorDto Actor => User.ToActor();

    public async Task<IActionResult> Index(string role = AppRoles.Customer, string? q = null, int page = 1, CancellationToken cancellationToken = default)
    {
        if (!Managed(role) || page < 1) return NotFound();
        var search = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        if (search is { Length: > 100 }) return BadRequest();
        if (demoAccounts is not null)
        {
            var all = demoAccounts.List(role).Where(u => search is null || $"{u.FirstName} {u.LastName} {u.Email} {u.PhoneNumber}".Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            return View(new UserListVm(role, all, search));
        }
        try
        {
            const int pageSize = 25;
            var result = await userService.SearchAsync(Actor, new UserFilterDto(Role: role, Search: search, Page: page, PageSize: pageSize), cancellationToken);
            var pages = Math.Max(1, (int)Math.Ceiling(result.Total / (double)pageSize));
            return View(new UserListVm(role, result.Items.Select(ToSummary).ToList(), search, page, pages));
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        if (demoAccounts is not null)
        {
            var u = demoAccounts.Find(id);
            if (u is null || !Managed(u.Role)) return NotFound();
            return View(new UserDetailsVm(u, pharmacy.State.Orders.Where(o => o.CustomerId == id || o.DriverId == id || o.ReviewedBy == id).ToList(), pharmacy.State.Addresses.Where(a => a.CustomerId == id).ToList()));
        }
        try
        {
            var detail = await userService.GetAsync(Actor, id, cancellationToken);
            if (!Managed(detail.User.Role)) return NotFound();
            return View(new UserDetailsVm(ToSummary(detail.User), detail.Orders.Select(ToViewModel).ToList(), detail.Addresses.Select(ToViewModel).ToList()));
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden) { return ex.Error == BusinessError.Forbidden ? Forbid() : NotFound(); }
    }

    public IActionResult Create() => View(new StaffCreateVm());
    [HttpPost]
    public async Task<IActionResult> Create(StaffCreateVm model, CancellationToken cancellationToken)
    {
        if (model.Role is not (AppRoles.Pharmacist or AppRoles.Driver)) ModelState.AddModelError("Role", ui.T("اختر صيدلياً أو سائقاً", "Choose Pharmacist or Driver"));
        if (!ModelState.IsValid) return View(model);
        try
        {
            Guid id;
            if (demoAccounts is not null)
            {
                id = demoAccounts.Add(model, model.Role) ?? throw new BusinessException(BusinessError.Validation, "Email already exists.", "البريد مستخدم بالفعل", "Email");
            }
            else
            {
                var created = await userService.CreateStaffAsync(Actor, new CreateStaffDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password, model.Role), cancellationToken);
                id = created.Id;
            }
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        if (demoAccounts is not null)
        {
            var u = demoAccounts.Find(id);
            return u is null || !Managed(u.Role) ? NotFound() : View(new UserEditVm { Id = id, FirstName = u.FirstName, LastName = u.LastName, Email = u.Email, PhoneNumber = u.PhoneNumber });
        }
        try
        {
            var u = (await userService.GetAsync(Actor, id, cancellationToken)).User;
            return !Managed(u.Role) ? NotFound() : View(new UserEditVm { Id = id, FirstName = u.FirstName, LastName = u.LastName, Email = u.Email, PhoneNumber = u.PhoneNumber });
        }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden) { return ex.Error == BusinessError.Forbidden ? Forbid() : NotFound(); }
    }

    [HttpPost]
    public async Task<IActionResult> Edit(UserEditVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (demoAccounts is not null)
            {
                var found = demoAccounts.Find(model.Id);
                if (found is null || !Managed(found.Role)) return NotFound();
                if (!demoAccounts.Edit(model)) throw new BusinessException(BusinessError.Validation, "Unable to save account.", "تعذر حفظ الحساب. تحقق من البريد.", "Email");
            }
            else await userService.UpdateAsync(Actor, model.Id, new UpdateUserDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber), cancellationToken);
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
    }
    [HttpPost]
    public async Task<IActionResult> SetActive(Guid id, bool active, CancellationToken cancellationToken)
    {
        if (demoAccounts is not null) return demoAccounts.SetActive(id, active) ? RedirectToAction(nameof(Details), new { id }) : BadRequest();
        try { await userService.SetActiveAsync(Actor, id, active, cancellationToken); return RedirectToAction(nameof(Details), new { id }); }
        catch (BusinessException ex) when (ex.Error is BusinessError.NotFound or BusinessError.Forbidden) { return ex.Error == BusinessError.Forbidden ? Forbid() : NotFound(); }
        catch (BusinessException) { return BadRequest(); }
    }

    private static UserSummaryVm ToSummary(UserDto u) => new(u.Id, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.Role, u.IsActive, u.PhoneNumberConfirmed);
    private static AddressVm ToViewModel(AddressDto a) => new()
    {
        Id = a.Id,
        CustomerId = a.CustomerId,
        Label = a.Label,
        ZoneId = a.ZoneId,
        Governorate = a.Governorate,
        City = a.City,
        District = a.District,
        Street = a.Street,
        BuildingNumber = a.BuildingNumber,
        Floor = a.Floor,
        Apartment = a.Apartment,
        Landmark = a.Landmark,
        Directions = a.Directions,
        Latitude = a.Latitude,
        Longitude = a.Longitude,
        IsDefault = a.IsDefault
    };
    private static OrderVm ToViewModel(OrderDto o)
    {
        var order = new OrderVm
        {
            Id = o.Id,
            CustomerId = o.CustomerId,
            DriverId = o.DriverId,
            ReviewedBy = o.ReviewedBy,
            ReviewedAt = o.ReviewedAt,
            Status = o.Status,
            OrderType = o.OrderType,
            ShippingName = o.Shipping.Name,
            ShippingPhone = o.Shipping.Phone,
            UnavailablePolicy = o.UnavailablePolicy,
            DeliveryFee = o.DeliveryFee ?? 0,
            CouponDiscount = o.CouponDiscount ?? 0,
            CouponCodeSnapshot = o.CouponCodeSnapshot,
            PricingPending = !o.Total.HasValue,
            ConfirmedAt = o.ConfirmedAt,
            CreatedAt = o.CreatedAt,
            UpdatedAt = o.UpdatedAt,
            ShippingZoneAr = o.Shipping.ZoneAr,
            ShippingZoneEn = o.Shipping.ZoneEn,
            CancellationReason = o.CancellationReason,
            Address = new AddressVm { ZoneId = o.Shipping.ZoneId, Governorate = o.Shipping.Governorate, City = o.Shipping.City, District = o.Shipping.District, Street = o.Shipping.Street, BuildingNumber = o.Shipping.BuildingNumber, Floor = o.Shipping.Floor, Apartment = o.Shipping.Apartment, Landmark = o.Shipping.Landmark, Directions = o.Shipping.Directions, Latitude = o.Shipping.Latitude, Longitude = o.Shipping.Longitude }
        };
        order.Lines = o.Items.Select(i => new CartLineVm(new ProductVm { Id = i.ProductId, NameAr = i.NameAr, NameEn = i.NameEn, Price = i.UnitPrice }, i.Quantity) { ReplacementReason = i.ReplacementReason }).ToList();
        return order;
    }
}



//using System.Security.Claims;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Entities;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;

//namespace Pharmacy.Web.Areas.Admin.Controllers;

//[Area("Admin"), Authorize(Roles = AppRoles.Admin), AutoValidateAntiforgeryToken]
//public sealed class UsersController(IUserService userService, IPharmacyUiService pharmacy, UiText ui, DevelopmentAccounts? demoAccounts = null) : Controller
//{
//    private static bool Managed(string role) => role is AppRoles.Customer or AppRoles.Pharmacist or AppRoles.Driver;
//    private ActorDto Actor => new(Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!), User.FindFirstValue(ClaimTypes.Role)!);

//    public async Task<IActionResult> Index(string role = AppRoles.Customer, CancellationToken cancellationToken = default)
//    {
//        if (!Managed(role)) return NotFound();
//        if (demoAccounts is not null) return View(new UserListVm(role, demoAccounts.List(role)));
//        var page = await userService.SearchAsync(Actor, new UserFilterDto(Role: role, Page: 1, PageSize: 100), cancellationToken);
//        return View(new UserListVm(role, page.Items.Select(ToSummary).ToList()));
//    }

//    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
//    {
//        if (demoAccounts is not null)
//        {
//            var u = demoAccounts.Find(id);
//            if (u is null || !Managed(u.Role)) return NotFound();
//            return View(new UserDetailsVm(u, pharmacy.State.Orders.Where(o => o.CustomerId == id || o.DriverId == id || o.ReviewedBy == id).ToList(), pharmacy.State.Addresses.Where(a => a.CustomerId == id).ToList()));
//        }
//        try
//        {
//            var detail = await userService.GetAsync(Actor, id, cancellationToken);
//            if (!Managed(detail.User.Role)) return NotFound();
//            return View(new UserDetailsVm(ToSummary(detail.User), detail.Orders.Select(ToViewModel).ToList(), detail.Addresses.Select(ToViewModel).ToList()));
//        }
//        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
//    }

//    public IActionResult Create() => View(new StaffCreateVm());
//    [HttpPost]
//    public async Task<IActionResult> Create(StaffCreateVm model, CancellationToken cancellationToken)
//    {
//        if (model.Role is not (AppRoles.Pharmacist or AppRoles.Driver)) ModelState.AddModelError("Role", ui.T("اختر صيدلياً أو سائقاً", "Choose Pharmacist or Driver"));
//        if (!ModelState.IsValid) return View(model);
//        try
//        {
//            Guid id;
//            if (demoAccounts is not null)
//            {
//                id = demoAccounts.Add(model, model.Role) ?? throw new BusinessException(BusinessError.Validation, "Email already exists.", "البريد مستخدم بالفعل", "Email");
//            }
//            else
//            {
//                var created = await userService.CreateStaffAsync(Actor, new CreateStaffDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password, model.Role), cancellationToken);
//                id = created.Id;
//            }
//            return RedirectToAction(nameof(Details), new { id });
//        }
//        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
//    }

//    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
//    {
//        if (demoAccounts is not null)
//        {
//            var u = demoAccounts.Find(id);
//            return u is null || !Managed(u.Role) ? NotFound() : View(new UserEditVm { Id = id, FirstName = u.FirstName, LastName = u.LastName, Email = u.Email, PhoneNumber = u.PhoneNumber });
//        }
//        try
//        {
//            var u = (await userService.GetAsync(Actor, id, cancellationToken)).User;
//            return !Managed(u.Role) ? NotFound() : View(new UserEditVm { Id = id, FirstName = u.FirstName, LastName = u.LastName, Email = u.Email, PhoneNumber = u.PhoneNumber });
//        }
//        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
//    }

//    [HttpPost]
//    public async Task<IActionResult> Edit(UserEditVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        try
//        {
//            if (demoAccounts is not null)
//            {
//                var found = demoAccounts.Find(model.Id);
//                if (found is null || !Managed(found.Role)) return NotFound();
//                if (!demoAccounts.Edit(model)) throw new BusinessException(BusinessError.Validation, "Unable to save account.", "تعذر حفظ الحساب. تحقق من البريد.", "Email");
//            }
//            else await userService.UpdateAsync(Actor, model.Id, new UpdateUserDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber), cancellationToken);
//            return RedirectToAction(nameof(Details), new { id = model.Id });
//        }
//        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
//    }
//    [HttpPost]
//    public async Task<IActionResult> SetActive(Guid id, bool active, CancellationToken cancellationToken)
//    {
//        if (demoAccounts is not null) return demoAccounts.SetActive(id, active) ? RedirectToAction(nameof(Details), new { id }) : BadRequest();
//        try { await userService.SetActiveAsync(Actor, id, active, cancellationToken); return RedirectToAction(nameof(Details), new { id }); }
//        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
//    }

//    private static UserSummaryVm ToSummary(UserDto u) => new(u.Id, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.Role, u.IsActive, u.PhoneNumberConfirmed);
//    private static AddressVm ToViewModel(AddressDto a) => new()
//    {
//        Id = a.Id,
//        CustomerId = a.CustomerId,
//        Label = a.Label,
//        ZoneId = a.ZoneId,
//        Governorate = a.Governorate,
//        City = a.City,
//        District = a.District,
//        Street = a.Street,
//        BuildingNumber = a.BuildingNumber,
//        Floor = a.Floor,
//        Apartment = a.Apartment,
//        Landmark = a.Landmark,
//        Directions = a.Directions,
//        Latitude = a.Latitude,
//        Longitude = a.Longitude,
//        IsDefault = a.IsDefault
//    };
//    private static OrderVm ToViewModel(OrderDto o)
//    {
//        var order = new OrderVm
//        {
//            Id = o.Id,
//            CustomerId = o.CustomerId,
//            DriverId = o.DriverId,
//            ReviewedBy = o.ReviewedBy,
//            ReviewedAt = o.ReviewedAt,
//            Status = o.Status,
//            OrderType = o.OrderType,
//            ShippingName = o.Shipping.Name,
//            ShippingPhone = o.Shipping.Phone,
//            UnavailablePolicy = o.UnavailablePolicy,
//            DeliveryFee = o.DeliveryFee ?? 0,
//            CouponDiscount = o.CouponDiscount ?? 0,
//            CouponCodeSnapshot = o.CouponCodeSnapshot,
//            PricingPending = !o.Total.HasValue,
//            ConfirmedAt = o.ConfirmedAt,
//            CreatedAt = o.CreatedAt,
//            UpdatedAt = o.UpdatedAt,
//            ShippingZoneAr = o.Shipping.ZoneAr,
//            ShippingZoneEn = o.Shipping.ZoneEn,
//            CancellationReason = o.CancellationReason,
//            Address = new AddressVm { ZoneId = o.Shipping.ZoneId, Governorate = o.Shipping.Governorate, City = o.Shipping.City, District = o.Shipping.District, Street = o.Shipping.Street, BuildingNumber = o.Shipping.BuildingNumber, Floor = o.Shipping.Floor, Apartment = o.Shipping.Apartment, Landmark = o.Shipping.Landmark, Directions = o.Shipping.Directions, Latitude = o.Shipping.Latitude, Longitude = o.Shipping.Longitude }
//        };
//        order.Lines = o.Items.Select(i => new CartLineVm(new ProductVm { Id = i.ProductId, NameAr = i.NameAr, NameEn = i.NameEn, Price = i.UnitPrice }, i.Quantity) { ReplacementReason = i.ReplacementReason }).ToList();
//        return order;
//    }
//}



////using Microsoft.AspNetCore.Authorization;
////using Microsoft.AspNetCore.Mvc;
////using Pharmacy.DAL.Entities;
////using Pharmacy.Web.Models;
////using Pharmacy.Web.Services;

////namespace Pharmacy.Web.Areas.Admin.Controllers;

////[Area("Admin"),Authorize(Roles=AppRoles.Admin),AutoValidateAntiforgeryToken]
////public sealed class UsersController(DevelopmentAccounts accounts,IPharmacyUiService pharmacy,UiText ui):Controller
////{
////    private static bool Managed(string role)=>role is AppRoles.Customer or AppRoles.Pharmacist or AppRoles.Driver;
////    public IActionResult Index(string role=AppRoles.Customer)=>Managed(role)?View(new UserListVm(role,accounts.List(role))):NotFound();
////    public IActionResult Details(Guid id)
////    {
////        var user=accounts.Find(id);if(user==null||!Managed(user.Role))return NotFound();
////        return View(new UserDetailsVm(user,pharmacy.State.Orders.Where(o=>o.CustomerId==id||o.DriverId==id||o.ReviewedBy==id).ToList(),pharmacy.State.Addresses.Where(a=>a.CustomerId==id).ToList()));
////    }
////    public IActionResult Create()=>View(new StaffCreateVm());
////    [HttpPost] public IActionResult Create(StaffCreateVm model)
////    {
////        if(model.Role is not (AppRoles.Pharmacist or AppRoles.Driver))ModelState.AddModelError("Role",ui.T("اختر صيدلياً أو سائقاً","Choose Pharmacist or Driver"));
////        if(!ModelState.IsValid)return View(model);
////        var id=accounts.Add(model,model.Role);
////        if(id==null){ModelState.AddModelError("Email",ui.T("البريد مستخدم بالفعل","Email already exists"));return View(model);}
////        return RedirectToAction(nameof(Details),new{id});
////    }
////    public IActionResult Edit(Guid id)
////    {
////        var u=accounts.Find(id);if(u==null||!Managed(u.Role))return NotFound();
////        return View(new UserEditVm{Id=id,FirstName=u.FirstName,LastName=u.LastName,Email=u.Email,PhoneNumber=u.PhoneNumber});
////    }
////    [HttpPost] public IActionResult Edit(UserEditVm model)
////    {
////        var u=accounts.Find(model.Id);if(u==null||!Managed(u.Role))return NotFound();
////        if(!ModelState.IsValid)return View(model);
////        if(!accounts.Edit(model)){ModelState.AddModelError("Email",ui.T("تعذر حفظ الحساب. تحقق من البريد.","Unable to save account. Check email."));return View(model);}
////        return RedirectToAction(nameof(Details),new{id=model.Id});
////    }
////    [HttpPost] public IActionResult SetActive(Guid id,bool active)
////    {
////        if(!accounts.SetActive(id,active))return BadRequest();
////        return RedirectToAction(nameof(Details),new{id});
////    }
////}
