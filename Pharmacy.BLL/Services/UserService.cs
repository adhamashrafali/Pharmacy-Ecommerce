using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed partial class UserService
    (PharmacyDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roles) : IUserService
{
    private const string PhoneTokenProvider = "PharmaCare.PhoneVerification";
    private const string PhoneTokenName = "challenge";

    // Admin accounts are never listed, edited or disabled through this service.
    private static readonly string[] ManagedRoles = [AppRoles.Customer, AppRoles.Pharmacist, AppRoles.Driver];
    private static readonly string[] AllRoles = [AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver, AppRoles.Customer];

    [GeneratedRegex(@"^\+?[0-9]{10,15}$")] private static partial Regex PhonePattern();
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")] private static partial Regex EmailPattern();

    public async Task<PageDto<UserDto>> SearchAsync(ActorDto actor, UserFilterDto filter, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
        if (filter is null || filter.Page < 1 || filter.PageSize is < 1 or > 100 || filter.Role is not null && !ManagedRoles.Contains(filter.Role, StringComparer.Ordinal))
            throw Invalid("The user filter is invalid.");

        // Only accounts with exactly one managed role are listed; the role comes from the same join, so there is no per-row lookup.
        var q = from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where (r.Name == AppRoles.Customer || r.Name == AppRoles.Pharmacist || r.Name == AppRoles.Driver)
                      && db.UserRoles.Count(x => x.UserId == u.Id) == 1
                select new { User = u, Role = r.Name! };
        if (filter.Role is not null) q = q.Where(x => x.Role == filter.Role);
        if (filter.IsActive is bool active) q = q.Where(x => x.User.IsActive == active);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            if (term.Length > 100) throw Invalid("Search text must not exceed 100 characters.");
            q = q.Where(x => x.User.FirstName.Contains(term) || x.User.LastName.Contains(term)
                || (x.User.Email != null && x.User.Email.Contains(term)) || (x.User.PhoneNumber != null && x.User.PhoneNumber.Contains(term)));
        }

        var total = await q.CountAsync(cancellationToken);
        var rows = await q.OrderBy(x => x.User.LastName).ThenBy(x => x.User.FirstName).ThenBy(x => x.User.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
            .Select(x => new { x.User.Id, x.User.FirstName, x.User.LastName, x.User.Email, x.User.PhoneNumber, x.User.IsActive, x.User.PhoneNumberConfirmed, x.Role })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x => new UserDto(x.Id, x.FirstName, x.LastName, x.Email ?? "", x.PhoneNumber ?? "", x.Role, x.IsActive, x.PhoneNumberConfirmed)).ToList();
        return new PageDto<UserDto>(items, total, filter.Page, filter.PageSize);
    }

    public async Task<UserDetailsDto> GetAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
        var (user, role) = await LoadManagedAsync(id);

        // Related rows are found through the real foreign keys; image DTOs carry ids only, never bytes or storage keys.
        var orders = await db.Orders.AsNoTracking()
            .Include(o => o.OrderItems)
            .Include(o => o.Driver)
            .Include(o => o.PrescriptionImages)
            .Include(o => o.ProductRequests).ThenInclude(r => r.ProductRequestImages)
            .Where(o => o.CustomerId == id || o.DriverId == id || o.ReviewedBy == id)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Take(200)
            .ToListAsync(cancellationToken);
        var addresses = await db.Addresses.AsNoTracking().Where(a => a.CustomerId == id)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id).ToListAsync(cancellationToken);

        return new UserDetailsDto(Project(user, role), orders.Select(IdentityMappings.ToOrderDto).ToList(), addresses.Select(IdentityMappings.ToAddressDto).ToList());
    }

    public async Task<UserDto> CreateStaffAsync(ActorDto actor, CreateStaffDto input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
        ArgumentNullException.ThrowIfNull(input);
        if (input.Role is not (AppRoles.Pharmacist or AppRoles.Driver)) throw Invalid("Only Pharmacist or Driver accounts can be created here.", "Role");
        ValidateProfile(input.FirstName, input.LastName, input.Email, input.PhoneNumber, input.Password);
        if (!await roles.RoleExistsAsync(input.Role))
            throw new BusinessException(BusinessError.InvalidState, "The requested staff role is not initialized.", "دور الموظف المطلوب غير مهيأ.");

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = input.Email.Trim(),
            Email = input.Email.Trim(),
            EmailConfirmed = true,                  // provisioned by an administrator, not self-registered
            PhoneNumber = input.PhoneNumber.Trim(),
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        var created = await users.CreateAsync(user, input.Password);
        if (!created.Succeeded) throw IdentityFailure(created);
        var assigned = await users.AddToRoleAsync(user, input.Role);
        if (!assigned.Succeeded) throw IdentityFailure(assigned);     // leaving the transaction un-committed rolls the user back
        await tx.CommitAsync(cancellationToken);
        return Project(user, input.Role);
    }

    public async Task<UserDto> UpdateAsync(ActorDto actor, Guid id, UpdateUserDto input, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
        ArgumentNullException.ThrowIfNull(input);
        var (user, role) = await LoadManagedAsync(id);
        ValidateProfile(input.FirstName, input.LastName, input.Email, input.PhoneNumber, null);

        var oldEmail = user.Email;
        var oldPhone = user.PhoneNumber;
        user.FirstName = input.FirstName.Trim();
        user.LastName = input.LastName.Trim();
        user.Email = input.Email.Trim();
        user.UserName = input.Email.Trim();
        user.PhoneNumber = input.PhoneNumber.Trim();
        var phoneChanged = !string.Equals(oldPhone, user.PhoneNumber, StringComparison.Ordinal);
        var emailChanged = !string.Equals(oldEmail, user.Email, StringComparison.OrdinalIgnoreCase);
        if (phoneChanged) user.PhoneNumberConfirmed = false;        // a new number must be verified again
        if (emailChanged) user.EmailConfirmed = false;

        var result = await users.UpdateAsync(user);                // runs the Identity validators (unique email / user name)
        if (!result.Succeeded) throw IdentityFailure(result);
        if (phoneChanged) await users.RemoveAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
        if (phoneChanged || emailChanged) await users.UpdateSecurityStampAsync(user);
        return Project(user, role);
    }

    public async Task SetActiveAsync(ActorDto actor, Guid id, bool active, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
        var (user, _) = await LoadManagedAsync(id);
        if (user.IsActive == active) return;

        // The account row and every order / review / delivery relationship stay intact; only access changes.
        user.IsActive = active;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) throw IdentityFailure(result);
        // Rotating the stamp makes the cookie validator reject every existing session of this account on its next request.
        await users.UpdateSecurityStampAsync(user);
    }

    public async Task<IReadOnlyList<UserDto>> ActiveDriversAsync(ActorDto actor, string? search = null, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
        var q = from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where r.Name == AppRoles.Driver && u.IsActive && db.UserRoles.Count(x => x.UserId == u.Id) == 1
                select u;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (term.Length > 100) throw Invalid("Search text must not exceed 100 characters.");
            q = q.Where(u => u.FirstName.Contains(term) || u.LastName.Contains(term) || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }
        var rows = await q.OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ThenBy(u => u.Id).Take(200)
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.IsActive, u.PhoneNumberConfirmed })
            .ToListAsync(cancellationToken);
        return rows.Select(u => new UserDto(u.Id, u.FirstName, u.LastName, u.Email ?? "", u.PhoneNumber ?? "", AppRoles.Driver, u.IsActive, u.PhoneNumberConfirmed)).ToList();
    }

    public async Task<UserDto?> FindDriverAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, [AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
        if (id == Guid.Empty) return null;
        var user = await users.FindByIdAsync(id.ToString());
        if (user is null) return null;
        var membership = await users.GetRolesAsync(user);
        return membership.Count == 1 && membership[0] == AppRoles.Driver ? Project(user, AppRoles.Driver) : null;
    }

    // ---------------------------------------------------------------------------------------------------------------------

    /// <summary>Re-verifies the claimed actor against the database: active account holding exactly the claimed, allowed role.</summary>
    private async Task<ApplicationUser> RequireAsync(ActorDto actor, string[] allowed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || !allowed.Contains(actor.Role, StringComparer.Ordinal)) throw Forbidden();
        var user = await users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var actual = await users.GetRolesAsync(user);
        if (actual.Count != 1 || actual[0] != actor.Role || !AllRoles.Contains(actual[0], StringComparer.Ordinal)) throw Forbidden();
        return user;
    }

    /// <summary>Loads a Customer/Pharmacist/Driver with exactly one role. Admin accounts and everything else are NotFound.</summary>
    private async Task<(ApplicationUser User, string Role)> LoadManagedAsync(Guid id)
    {
        var user = id == Guid.Empty ? null : await users.FindByIdAsync(id.ToString());
        if (user is null) throw NotFound();
        var membership = await users.GetRolesAsync(user);
        if (membership.Count != 1 || !ManagedRoles.Contains(membership[0], StringComparer.Ordinal)) throw NotFound();
        return (user, membership[0]);
    }

    private static void ValidateProfile(string first, string last, string email, string phone, string? password)
    {
        if (string.IsNullOrWhiteSpace(first) || first.Trim().Length > 100 || string.IsNullOrWhiteSpace(last) || last.Trim().Length > 100)
            throw Invalid("First and last names are required and limited to 100 characters.", "FirstName");
        if (string.IsNullOrWhiteSpace(email) || email.Trim().Length > 256 || !EmailPattern().IsMatch(email.Trim())) throw Invalid("Enter a valid email address.", "Email");
        if (string.IsNullOrWhiteSpace(phone) || !PhonePattern().IsMatch(phone.Trim())) throw Invalid("Enter a phone number with 10 to 15 digits.", "PhoneNumber");
        if (password is not null && (password.Length < 12 || password.Length > 100)) throw Invalid("Password must contain 12 to 100 characters.", "Password");
    }

    private static UserDto Project(ApplicationUser u, string role) => new(u.Id, u.FirstName, u.LastName, u.Email ?? "", u.PhoneNumber ?? "", role, u.IsActive, u.PhoneNumberConfirmed);
    private static BusinessException Invalid(string message, string? field = null) => new(BusinessError.Validation, message, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
    private static BusinessException NotFound() => new(BusinessError.NotFound, "The account was not found.", "الحساب غير موجود.");

    private static BusinessException IdentityFailure(IdentityResult result)
    {
        var errors = result.Errors.ToList();
        if (errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")) return Invalid("An account with this email already exists.", "Email");
        if (errors.Any(e => e.Code.StartsWith("Password", StringComparison.OrdinalIgnoreCase)))
            return new BusinessException(BusinessError.Validation, "The password must have at least 12 characters with upper and lower case letters, a digit and a symbol.",
                "يجب ألا تقل كلمة المرور عن 12 حرفاً وأن تحتوي على حرف كبير وحرف صغير ورقم ورمز.", "Password");
        return Invalid("Unable to save the account.");
    }
}



////using Pharmacy.BLL.DTOs;
////using Pharmacy.BLL.Interfaces;
////using Pharmacy.DAL.Data;
////using Pharmacy.DAL.Entities;
////using Microsoft.AspNetCore.Identity;
////using Microsoft.EntityFrameworkCore;
////using Pharmacy.BLL.Exceptions;

////namespace Pharmacy.BLL.Services;

////public sealed class UserService : IUserService
////{
////    private readonly PharmacyDbContext _db;
////    private readonly UserManager<ApplicationUser> _users;
////    private readonly RoleManager<IdentityRole<Guid>> _roles;

////    public UserService(PharmacyDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roles)
////    {
////        _db = db;
////        _users = users;
////        _roles = roles;
////    }

////    public Task<PageDto<UserDto>> SearchAsync(ActorDto actor, UserFilterDto filter, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require active Admin; validate role/search/page bounds.
////        // TODO 2: Query ApplicationUser and Identity memberships, apply role/activity/name filters, stable sorting and bounded pagination.
////        // TODO 3: Project safe UserDto records and total count; exclude password hashes, stamps and tokens.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.SearchAsync is not implemented.");
////    }

////    public Task<UserDetailsDto> GetAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require Admin and a valid target Guid; load supported Customer/Pharmacist/Driver user or raise NotFound.
////        // TODO 2: Query related Orders by customer/driver/reviewer and owned Addresses using actual FKs; no separate user tables.
////        // TODO 3: Project safe user and historical order/address details without private image bytes.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.GetAsync is not implemented.");
////    }

////    public Task<UserDto> CreateStaffAsync(ActorDto actor, CreateStaffDto input, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require active Admin; allow only Pharmacist or Driver, never public Admin creation.
////        // TODO 2: Validate names/email/phone/password and uniqueness using Identity managers.
////        // TODO 3: Create ApplicationUser and exactly one role membership in a transaction; compensate or roll back on failure.
////        // TODO 4: Return the safe user projection; do not store plaintext passwords.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.CreateStaffAsync is not implemented.");
////    }

////    public Task<UserDto> UpdateAsync(ActorDto actor, Guid id, UpdateUserDto input, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require Admin; load the managed account and preserve its Guid and single existing role.
////        // TODO 2: Validate field lengths and normalized email uniqueness; use UserManager to update Identity properties.
////        // TODO 3: Reset phone confirmation if phone changes; rotate security stamp/revoke affected sessions.
////        // TODO 4: Save atomically and return safe UserDto; never duplicate Identity properties in other tables.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.UpdateAsync is not implemented.");
////    }

////    public Task SetActiveAsync(ActorDto actor, Guid id, bool active, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require Admin; validate managed Customer/Pharmacist/Driver target and prevent unsupported Admin edits.
////        // TODO 2: Load ApplicationUser and set IsActive; invalidate sessions by security stamp.
////        // TODO 3: Save without deleting account or historical relationships; report missing account and invalid role.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.SetActiveAsync is not implemented.");
////    }

////    public Task<IReadOnlyList<UserDto>> ActiveDriversAsync(ActorDto actor, string? search = null, CancellationToken cancellationToken = default)
////    {
////        // TODO 1: Require Admin or Pharmacist; validate search input.
////        // TODO 2: Query active ApplicationUsers with exactly the Driver role; filter by name/phone.
////        // TODO 3: Return safe driver dropdown projections; assignment must revalidate eligibility inside its own transaction.
////        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
////        throw new NotImplementedException("UserService.ActiveDriversAsync is not implemented.");
////    }
////}

//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Data;
//using Pharmacy.DAL.Entities;

//namespace Pharmacy.BLL.Services;

//public sealed class UserService
//    (PharmacyDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roles) : IUserService
//{
//    private static readonly string[] AllowedRoles = [AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Driver, AppRoles.Customer];

//    public async Task<PageDto<UserDto>> SearchAsync(ActorDto actor, UserFilterDto filter, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
//        if (filter.Page < 1 || filter.PageSize is < 1 or > 100 || filter.Role is not null && !AllowedRoles.Contains(filter.Role, StringComparer.Ordinal)) throw Invalid("The user filter is invalid.");
//        var q = from u in db.Users join ur in db.UserRoles on u.Id equals ur.UserId join r in db.Roles on ur.RoleId equals r.Id select new { User = u, Role = r.Name! };
//        if (filter.Role is not null) q = q.Where(x => x.Role == filter.Role);
//        if (filter.IsActive is bool active) q = q.Where(x => x.User.IsActive == active);
//        if (!string.IsNullOrWhiteSpace(filter.Search))
//        {
//            var term = filter.Search.Trim();
//            if (term.Length > 100) throw Invalid("Search text must not exceed 100 characters.");
//            q = q.Where(x => x.User.FirstName.Contains(term) || x.User.LastName.Contains(term) || x.User.Email!.Contains(term) || x.User.PhoneNumber!.Contains(term));
//        }
//        var total = await q.CountAsync(cancellationToken);
//        var rows = await q.OrderBy(x => x.User.LastName).ThenBy(x => x.User.FirstName).ThenBy(x => x.User.Id)
//            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToListAsync(cancellationToken);
//        var valid = new List<UserDto>();
//        foreach (var row in rows)
//        {
//            var membership = await users.GetRolesAsync(row.User);
//            if (membership.Count == 1 && membership[0] == row.Role && AllowedRoles.Contains(row.Role, StringComparer.Ordinal)) valid.Add(Project(row.User, row.Role));
//        }
//        return new PageDto<UserDto>(valid, total, filter.Page, filter.PageSize);
//    }

//    public async Task<UserDetailsDto> GetAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
//        if (id == Guid.Empty) throw NotFound();
//        var user = await db.Users.Include(u => u.Addresses).ThenInclude(a => a.Zone).SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
//        if (user is null) throw NotFound();
//        var userRoles = await users.GetRolesAsync(user);
//        if (userRoles.Count != 1 || !AllowedRoles.Contains(userRoles.FirstOrDefault() ?? "", StringComparer.Ordinal)) throw NotFound();
//        var orders = await db.Orders.AsNoTracking().Where(o => o.CustomerId == id || o.DriverId == id || o.ReviewedBy == id)
//            .OrderByDescending(o => o.CreatedAt).Select(o => new OrderDto(o.Id, o.CustomerId, o.DriverId, o.Driver == null ? null : o.Driver.FirstName + " " + o.Driver.LastName,
//                o.OrderType, o.Status, o.UnavailablePolicy,
//                new ShippingAddressDto(o.ZoneId, o.ShippingZoneAr, o.ShippingZoneEn, o.ShippingName, o.ShippingPhone, o.ShippingGovernorate, o.ShippingCity, o.ShippingDistrict, o.ShippingStreet, o.ShippingBuildingNumber, o.ShippingFloor, o.ShippingApartment, o.ShippingLandmark, o.ShippingDirections, o.Latitude, o.Longitude),
//                new List<OrderItemDto>(), o.Subtotal, o.CouponDiscount, o.DeliveryFee, o.Total, o.CouponId, o.CouponCodeSnapshot, o.CancellationReason, o.ReviewedBy, o.ReviewedAt, o.ConfirmedAt, o.CreatedAt, o.UpdatedAt,
//                new List<ImageDto>(), new List<ProductRequestDto>())).ToListAsync(cancellationToken);
//        var addresses = user.Addresses.Select(a => new AddressDto(a.Id, a.CustomerId, a.Label, a.ZoneId, a.Governorate, a.City, a.District, a.Street, a.BuildingNumber, a.Floor, a.Apartment, a.Landmark, a.Directions, a.Latitude, a.Longitude, a.IsDefault)).ToList();
//        return new UserDetailsDto(Project(user, userRoles[0]), orders, addresses);
//    }

//    public async Task<UserDto> CreateStaffAsync(ActorDto actor, CreateStaffDto input, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
//        if (input.Role is not (AppRoles.Pharmacist or AppRoles.Driver)) throw Invalid("Only Pharmacist or Driver accounts can be created here.", "Role");
//        ValidateProfile(input.FirstName, input.LastName, input.Email, input.PhoneNumber, input.Password);
//        if (!await roles.RoleExistsAsync(input.Role)) throw new BusinessException(BusinessError.InvalidState, "The requested staff role is not initialized.", "دور الموظف المطلوب غير مهيأ.");
//        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = input.Email.Trim(), Email = input.Email.Trim(), PhoneNumber = input.PhoneNumber.Trim(), FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), IsActive = true, CreatedAt = DateTime.UtcNow };
//        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
//        var created = await users.CreateAsync(user, input.Password);
//        if (!created.Succeeded) throw IdentityFailure(created);
//        var assigned = await users.AddToRoleAsync(user, input.Role);
//        if (!assigned.Succeeded) { await users.DeleteAsync(user); throw IdentityFailure(assigned); }
//        await tx.CommitAsync(cancellationToken);
//        return Project(user, input.Role);
//    }

//    public async Task<UserDto> UpdateAsync(ActorDto actor, Guid id, UpdateUserDto input, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
//        var user = await users.FindByIdAsync(id.ToString());
//        if (user is null) throw NotFound();
//        var membership = await users.GetRolesAsync(user);
//        if (membership.Count != 1 || membership[0] == AppRoles.Admin || !AllowedRoles.Contains(membership.FirstOrDefault() ?? "", StringComparer.Ordinal)) throw NotFound();
//        ValidateProfile(input.FirstName, input.LastName, input.Email, input.PhoneNumber, null);
//        var oldEmail = user.Email;
//        var oldPhone = user.PhoneNumber;
//        user.FirstName = input.FirstName.Trim(); user.LastName = input.LastName.Trim(); user.Email = input.Email.Trim(); user.UserName = input.Email.Trim(); user.PhoneNumber = input.PhoneNumber.Trim();
//        if (!string.Equals(oldPhone, user.PhoneNumber, StringComparison.Ordinal)) user.PhoneNumberConfirmed = false;
//        var result = await users.UpdateAsync(user);
//        if (!result.Succeeded) throw IdentityFailure(result);
//        if (!string.Equals(oldEmail, user.Email, StringComparison.OrdinalIgnoreCase) || !string.Equals(oldPhone, user.PhoneNumber, StringComparison.Ordinal)) await users.UpdateSecurityStampAsync(user);
//        return Project(user, membership[0]);
//    }

//    public async Task SetActiveAsync(ActorDto actor, Guid id, bool active, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin], cancellationToken);
//        var user = await users.FindByIdAsync(id.ToString());
//        if (user is null) throw NotFound();
//        var membership = await users.GetRolesAsync(user);
//        if (membership.Count != 1 || membership[0] == AppRoles.Admin || !AllowedRoles.Contains(membership.FirstOrDefault() ?? "", StringComparer.Ordinal)) throw NotFound();
//        if (user.IsActive == active) return;
//        user.IsActive = active;
//        var result = await users.UpdateAsync(user);
//        if (!result.Succeeded) throw IdentityFailure(result);
//        await users.UpdateSecurityStampAsync(user);
//    }

//    public async Task<IReadOnlyList<UserDto>> ActiveDriversAsync(ActorDto actor, string? search = null, CancellationToken cancellationToken = default)
//    {
//        await RequireAsync(actor, [AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
//        var q = from u in db.Users join ur in db.UserRoles on u.Id equals ur.UserId join r in db.Roles on ur.RoleId equals r.Id where r.Name == AppRoles.Driver && u.IsActive select u;
//        if (!string.IsNullOrWhiteSpace(search))
//        {
//            var term = search.Trim(); if (term.Length > 100) throw Invalid("Search text must not exceed 100 characters.");
//            q = q.Where(u => u.FirstName.Contains(term) || u.LastName.Contains(term) || u.PhoneNumber!.Contains(term));
//        }
//        var result = await q.OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ToListAsync(cancellationToken);
//        var valid = new List<UserDto>();
//        foreach (var user in result) if ((await users.GetRolesAsync(user)).Count == 1) valid.Add(Project(user, AppRoles.Driver));
//        return valid;
//    }

//    private async Task<ApplicationUser> RequireAsync(ActorDto actor, string[] allowed, CancellationToken ct)
//    {
//        ct.ThrowIfCancellationRequested();
//        if (actor.UserId == Guid.Empty || !allowed.Contains(actor.Role, StringComparer.Ordinal)) throw Forbidden();
//        var user = await users.FindByIdAsync(actor.UserId.ToString());
//        if (user is null || !user.IsActive) throw Forbidden();
//        var actual = await users.GetRolesAsync(user);
//        if (actual.Count != 1 || actual[0] != actor.Role) throw Forbidden();
//        return user;
//    }
//    private static void ValidateProfile(string first, string last, string email, string phone, string? password)
//    {
//        if (string.IsNullOrWhiteSpace(first) || first.Trim().Length > 100 || string.IsNullOrWhiteSpace(last) || last.Trim().Length > 100) throw Invalid("First and last names are required and limited to 100 characters.");
//        if (string.IsNullOrWhiteSpace(email) || email.Trim().Length > 256 || !System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$")) throw Invalid("Enter a valid email address.", "Email");
//        if (string.IsNullOrWhiteSpace(phone) || phone.Trim().Length > 16) throw Invalid("Enter a valid phone number.", "PhoneNumber");
//        if (password is not null && (password.Length < 12 || password.Length > 100)) throw Invalid("Password must contain 12 to 100 characters.", "Password");
//    }
//    private static UserDto Project(ApplicationUser u, string role) => new(u.Id, u.FirstName, u.LastName, u.Email ?? "", u.PhoneNumber ?? "", role, u.IsActive, u.PhoneNumberConfirmed);
//    private static BusinessException Invalid(string message, string? field = null) => new(BusinessError.Validation, message, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
//    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
//    private static BusinessException NotFound() => new(BusinessError.NotFound, "The account was not found.", "الحساب غير موجود.");
//    private static BusinessException IdentityFailure(IdentityResult result)
//    {
//        var errors = result.Errors.ToList();
//        if (errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")) return Invalid("An account with this email already exists.", "Email");
//        if (errors.Any(e => e.Code.Contains("Password", StringComparison.OrdinalIgnoreCase))) return Invalid("The password does not meet the security requirements.", "Password");
//        return Invalid("Unable to save the account.");
//    }
//}
