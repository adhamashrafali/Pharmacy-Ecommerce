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
public sealed class UsersController(IUserService userService, UiText ui) : Controller
{
    private static bool Managed(string role) => role is AppRoles.Customer or AppRoles.Pharmacist or AppRoles.Driver;
    private ActorDto Actor => User.ToActor();

    public async Task<IActionResult> Index(string role = AppRoles.Customer, string? q = null, int page = 1, CancellationToken cancellationToken = default)
    {
        if (!Managed(role) || page < 1) return NotFound();
        var search = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        if (search is { Length: > 100 }) return BadRequest();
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
            var created = await userService.CreateStaffAsync(Actor, new CreateStaffDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password, model.Role), cancellationToken);
            id = created.Id;
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
    }

    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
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
            await userService.UpdateAsync(Actor, model.Id, new UpdateUserDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber), cancellationToken);
            return RedirectToAction(nameof(Details), new { id = model.Id });
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return Forbid(); }
        catch (BusinessException ex) when (ex.Error == BusinessError.NotFound) { return NotFound(); }
        catch (BusinessException ex) { ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message)); return View(model); }
    }
    [HttpPost]
    public async Task<IActionResult> SetActive(Guid id, bool active, CancellationToken cancellationToken)
    {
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
