using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed partial class AuthenticationService : IAuthenticationService
{
    // The phone challenge (send time + failed attempts) is stored in the standard Identity AspNetUserTokens table,
    // so the cooldown, expiry and attempt limit survive restarts and work across several web instances.
    private const string PhoneTokenProvider = "PharmaCare.PhoneVerification";
    private const string PhoneTokenName = "challenge";
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    private const int MaxFailedAttempts = 5;

    private static readonly string[] AllowedRoles = [AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Customer, AppRoles.Driver];

    // Serialises verification attempts per user inside one process so concurrent guesses cannot bypass the attempt limit.
    private static readonly SemaphoreSlim[] Gates = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    [GeneratedRegex(@"^\d{6}$")] private static partial Regex CodePattern();
    [GeneratedRegex(@"^\+?[0-9]{10,15}$")] private static partial Regex PhonePattern();
    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")] private static partial Regex EmailPattern();

    private sealed record PhoneChallenge(string Phone, DateTime SentAtUtc, int Attempts);

    private readonly PharmacyDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly RoleManager<IdentityRole<Guid>> _roles;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IIdentityDelivery _delivery;
    private readonly ILogger<AuthenticationService> _logger;

    public AuthenticationService(PharmacyDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roles,
        SignInManager<ApplicationUser> signIn, IIdentityDelivery delivery, ILogger<AuthenticationService> logger)
    {
        _db = db;
        _users = users;
        _roles = roles;
        _signIn = signIn;
        _delivery = delivery;
        _logger = logger;
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Sign in / out / registration
    // ---------------------------------------------------------------------------------------------------------------------

    public async Task<UserDto> SignInAsync(LoginDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input is null || string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password)
            || input.Email.Length > 256 || input.Password.Length > 256) throw Invalid("Enter a valid email and password.");

        var user = await _users.FindByEmailAsync(input.Email.Trim());
        if (user is null || !user.IsActive) throw Invalid("Email or password is incorrect.");

        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || !AllowedRoles.Contains(roles[0], StringComparer.Ordinal)) throw Invalid("Email or password is incorrect.");
        if (await _users.IsLockedOutAsync(user)) throw Invalid("Email or password is incorrect.");

        if (!await _users.CheckPasswordAsync(user, input.Password))
        {
            await _users.AccessFailedAsync(user);        // five failures lock the account for five minutes (Identity options)
            throw Invalid("Email or password is incorrect.");
        }
        await _users.ResetAccessFailedCountAsync(user);
        cancellationToken.ThrowIfCancellationRequested();
        return Project(user, roles[0]);
    }

    public async Task<Guid> RegisterCustomerAsync(RegisterCustomerDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.FirstName) || input.FirstName.Trim().Length > 100 || string.IsNullOrWhiteSpace(input.LastName) || input.LastName.Trim().Length > 100)
            throw Invalid("Enter a first and last name of at most 100 characters.", "FirstName");
        if (string.IsNullOrWhiteSpace(input.Email) || input.Email.Trim().Length > 256 || !EmailPattern().IsMatch(input.Email.Trim()))
            throw Invalid("Enter a valid email address.", "Email");
        if (string.IsNullOrWhiteSpace(input.PhoneNumber) || !PhonePattern().IsMatch(input.PhoneNumber.Trim()))
            throw Invalid("Enter a phone number with 10 to 15 digits.", "PhoneNumber");
        if (string.IsNullOrEmpty(input.Password) || input.Password.Length < 12 || input.Password.Length > 100)
            throw Invalid("Password must contain 12 to 100 characters.", "Password");
        if (!await _roles.RoleExistsAsync(AppRoles.Customer))
            throw new BusinessException(BusinessError.InvalidState, "The Customer role has not been initialized.", "لم يتم تهيئة دور العميل.");

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = input.Email.Trim(),
            Email = input.Email.Trim(),
            PhoneNumber = input.PhoneNumber.Trim(),
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        var created = await _users.CreateAsync(user, input.Password);
        if (!created.Succeeded) throw IdentityFailure(created, "Unable to create the account.");

        // The role is always Customer; the DTO has no role field. A failed assignment rolls the user row back with the transaction.
        var added = await _users.AddToRoleAsync(user, AppRoles.Customer);
        if (!added.Succeeded) throw IdentityFailure(added, "Unable to assign the Customer role.");
        await tx.CommitAsync(cancellationToken);
        return user.Id;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Signs out of the application cookie only. The account is untouched; the MVC caller clears its own session.
        await _signIn.SignOutAsync();
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Password recovery / change
    // ---------------------------------------------------------------------------------------------------------------------

    public async Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Unknown, disabled and eligible accounts all complete identically and silently.
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return;
        try
        {
            var user = await _users.FindByEmailAsync(email.Trim());
            if (user is null || !user.IsActive) return;
            var token = await _users.GeneratePasswordResetTokenAsync(user);
            await _delivery.SendPasswordResetAsync(user.Email!, user.Id, token, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // Delivery problems must not change the response (account enumeration). Neither the token nor the address is logged.
            _logger.LogError(ex, "Password recovery delivery failed.");
        }
    }

    public async Task ResetPasswordAsync(ResetPasswordDto input, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrEmpty(input.Password) || input.Password.Length > 100) throw Invalid("Password must contain 12 to 100 characters.", "Password");

        var user = input.UserId == Guid.Empty ? null : await _users.FindByIdAsync(input.UserId.ToString());
        if (user is null || !user.IsActive || string.IsNullOrWhiteSpace(input.Token)) throw Invalid("The reset link is invalid or expired.");

        var result = await _users.ResetPasswordAsync(user, input.Token, input.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code.StartsWith("Password", StringComparison.Ordinal))) throw IdentityFailure(result, "The password is not acceptable.");
            throw Invalid("The reset link is invalid or expired.");
        }

        // ResetPasswordAsync already rotated the security stamp, so every existing session is rejected on its next request.
        await _users.ResetAccessFailedCountAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        await _users.RemoveAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
    }

    public async Task ChangePasswordAsync(ActorDto actor, ChangePasswordDto input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var user = await ActiveActorAsync(actor, cancellationToken);
        if (string.IsNullOrEmpty(input.CurrentPassword) || string.IsNullOrEmpty(input.Password) || input.Password.Length > 100)
            throw Invalid("Enter your current password and a new password of 12 to 100 characters.", "Password");

        var result = await _users.ChangePasswordAsync(user, input.CurrentPassword, input.Password);
        if (!result.Succeeded) throw IdentityFailure(result, "The current password or new password is invalid.");

        await _users.UpdateSecurityStampAsync(user);
        await _users.RemoveAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Phone verification
    // ---------------------------------------------------------------------------------------------------------------------

    public async Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var user = await ActiveActorAsync(actor, cancellationToken);
        if (string.IsNullOrWhiteSpace(user.PhoneNumber)) throw Invalid("Add a phone number before verifying it.", "PhoneNumber");
        if (user.PhoneNumberConfirmed)
            throw new BusinessException(BusinessError.RuleViolation, "Your phone number is already verified.", "رقم هاتفك مؤكد بالفعل.");

        var gate = GateFor(user.Id);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = DateTime.UtcNow;
            var prior = await LoadChallengeAsync(user);
            if (prior is not null && prior.Phone == user.PhoneNumber && now - prior.SentAtUtc < ResendCooldown)
            {
                var wait = (int)Math.Ceiling((ResendCooldown - (now - prior.SentAtUtc)).TotalSeconds);
                throw new BusinessException(BusinessError.RuleViolation, $"Wait {wait} seconds before requesting another code.", $"انتظر {wait} ثانية قبل طلب رمز جديد.");
            }

            var code = await _users.GenerateChangePhoneNumberTokenAsync(user, user.PhoneNumber);
            try { await _delivery.SendPhoneCodeAsync(user.PhoneNumber, code, cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Phone verification code could not be delivered for user {UserId}.", user.Id);
                throw new BusinessException(BusinessError.InvalidState, "The verification code could not be delivered. Try again later.", "تعذر إرسال رمز التحقق. حاول لاحقاً.");
            }
            await SaveChallengeAsync(user, new PhoneChallenge(user.PhoneNumber, now, 0));   // the code itself is never stored or logged
        }
        finally { gate.Release(); }
    }

    public async Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default)
    {
        var user = await ActiveActorAsync(actor, cancellationToken);
        var trimmed = code?.Trim() ?? "";
        if (!CodePattern().IsMatch(trimmed)) throw Invalid("The verification code is invalid or expired.", "Code");
        if (user.PhoneNumberConfirmed) return;                          // already verified: nothing to consume

        var gate = GateFor(user.Id);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var challenge = await LoadChallengeAsync(user);
            if (challenge is null) throw BadCode();

            if (challenge.Phone != user.PhoneNumber || DateTime.UtcNow - challenge.SentAtUtc > CodeLifetime)
            {
                await _users.RemoveAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
                throw BadCode();
            }
            if (challenge.Attempts >= MaxFailedAttempts) throw BadCode();   // locked until a new code is requested

            var result = await _users.ChangePhoneNumberAsync(user, user.PhoneNumber!, trimmed);
            if (!result.Succeeded)
            {
                await SaveChallengeAsync(user, challenge with { Attempts = challenge.Attempts + 1 });
                throw BadCode();
            }
            // Single use: the challenge is destroyed on success, and ChangePhoneNumberAsync rotated the security stamp,
            // which also invalidates the code itself. The MVC caller refreshes the sign-in cookie.
            await _users.RemoveAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
        }
        finally { gate.Release(); }
    }

    public async Task<bool> IsPhoneVerifiedAsync(ActorDto actor, CancellationToken cancellationToken = default)
    {
        var user = await ActiveActorAsync(actor, cancellationToken);
        return user.PhoneNumberConfirmed;
    }

    // ---------------------------------------------------------------------------------------------------------------------
    // Session validation (called by the cookie middleware on every request)
    // ---------------------------------------------------------------------------------------------------------------------

    public async Task<bool> ValidateSessionAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        if (principal?.Identity?.IsAuthenticated != true) return false;
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id == Guid.Empty) return false;
        var user = await _users.FindByIdAsync(id.ToString());
        if (user is null || !user.IsActive) return false;
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || !AllowedRoles.Contains(roles[0], StringComparer.Ordinal)) return false;
        var stamp = principal.FindFirstValue(_users.Options.ClaimsIdentity.SecurityStampClaimType);
        var current = await _users.GetSecurityStampAsync(user);
        if (!string.Equals(stamp, current, StringComparison.Ordinal)) return false;
        return principal.FindAll(ClaimTypes.Role).Count() == 1 && principal.IsInRole(roles[0]);
    }

    // ---------------------------------------------------------------------------------------------------------------------

    private async Task<ApplicationUser> ActiveActorAsync(ActorDto actor, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || !AllowedRoles.Contains(actor.Role, StringComparer.Ordinal))
            throw new BusinessException(BusinessError.Forbidden, "Authentication is required.", "يلزم تسجيل الدخول.");
        var user = await _users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw new BusinessException(BusinessError.Forbidden, "This account is unavailable.", "هذا الحساب غير متاح.");
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != actor.Role) throw new BusinessException(BusinessError.Forbidden, "The account role is invalid.", "دور الحساب غير صالح.");
        return user;
    }

    private async Task<PhoneChallenge?> LoadChallengeAsync(ApplicationUser user)
    {
        var raw = await _users.GetAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName);
        if (string.IsNullOrEmpty(raw)) return null;
        try { return JsonSerializer.Deserialize<PhoneChallenge>(raw); }
        catch (JsonException) { return null; }
    }

    private async Task SaveChallengeAsync(ApplicationUser user, PhoneChallenge challenge)
    {
        var result = await _users.SetAuthenticationTokenAsync(user, PhoneTokenProvider, PhoneTokenName, JsonSerializer.Serialize(challenge));
        if (!result.Succeeded) throw Invalid("The verification code could not be issued. Try again later.");
    }

    private static SemaphoreSlim GateFor(Guid userId) => Gates[(userId.GetHashCode() & int.MaxValue) % Gates.Length];

    private static UserDto Project(ApplicationUser u, string role) => new(u.Id, u.FirstName, u.LastName, u.Email ?? "", u.PhoneNumber ?? "", role, u.IsActive, u.PhoneNumberConfirmed);
    private static BusinessException Invalid(string message, string? field = null) => new(BusinessError.Validation, message, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
    private static BusinessException BadCode() => new(BusinessError.Validation, "The verification code is invalid or expired.", "رمز التحقق غير صالح أو انتهت صلاحيته.", "Code");

    private static BusinessException IdentityFailure(IdentityResult result, string fallback)
    {
        var codes = result.Errors.Select(e => e.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (codes.Contains("DuplicateEmail") || codes.Contains("DuplicateUserName")) return Invalid("An account with this email already exists.", "Email");
        if (codes.Contains("PasswordMismatch")) return new BusinessException(BusinessError.Validation, "The current password is incorrect.", "كلمة المرور الحالية غير صحيحة.", "CurrentPassword");
        if (codes.Any(c => c.StartsWith("Password", StringComparison.OrdinalIgnoreCase)))
            return new BusinessException(BusinessError.Validation, "The password must have at least 12 characters with upper and lower case letters, a digit and a symbol.",
                "يجب ألا تقل كلمة المرور عن 12 حرفاً وأن تحتوي على حرف كبير وحرف صغير ورقم ورمز.", "Password");
        return Invalid(fallback);
    }
}



//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Data;
//using Pharmacy.DAL.Entities;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using System.Security.Claims;
//using System.Text.RegularExpressions;
//using Pharmacy.BLL.Exceptions;
//using Microsoft.Extensions.Caching.Memory;

//namespace Pharmacy.BLL.Services;

//public sealed class AuthenticationService : IAuthenticationService
//{
//    private readonly PharmacyDbContext _db;
//    private readonly UserManager<ApplicationUser> _users;
//    private readonly RoleManager<IdentityRole<Guid>> _roles;
//    private static readonly string[] AllowedRoles = [AppRoles.Admin, AppRoles.Pharmacist, AppRoles.Customer, AppRoles.Driver];
//    private readonly IIdentityDelivery _delivery;
//    private readonly IMemoryCache _cache;
//    private sealed class PhoneChallenge(string phone, DateTimeOffset sentAt)
//    {
//        public string Phone { get; } = phone;
//        public DateTimeOffset SentAt { get; } = sentAt;
//        public int Attempts;
//        public bool Used;
//        public readonly SemaphoreSlim Gate = new(1, 1);
//    }
//    public AuthenticationService(PharmacyDbContext db, UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roles, IIdentityDelivery delivery, IMemoryCache cache)
//    {
//        _db = db;
//        _users = users;
//        _roles = roles;
//        _delivery = delivery;
//        _cache = cache;
//    }
//    public async Task<UserDto> SignInAsync(LoginDto input, CancellationToken cancellationToken = default)
//    {
//        cancellationToken.ThrowIfCancellationRequested();
//        if (string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password)) throw Invalid("Enter a valid email and password.");
//        var user = await _users.FindByEmailAsync(input.Email.Trim());
//        if (user is null || !user.IsActive) throw Invalid("Email or password is incorrect.");
//        var roles = await _users.GetRolesAsync(user);
//        if (roles.Count != 1 || !AllowedRoles.Contains(roles[0], StringComparer.Ordinal)) throw Invalid("Email or password is incorrect.");
//        if (await _users.IsLockedOutAsync(user)) throw Invalid("Email or password is incorrect.");
//        if (!await _users.CheckPasswordAsync(user, input.Password))
//        {
//            await _users.AccessFailedAsync(user);
//            throw Invalid("Email or password is incorrect.");
//        }
//        await _users.ResetAccessFailedCountAsync(user);
//        cancellationToken.ThrowIfCancellationRequested();
//        return Project(user, roles[0]);
//    }

//    public async Task<Guid> RegisterCustomerAsync(RegisterCustomerDto input, CancellationToken cancellationToken = default)
//    {
//        cancellationToken.ThrowIfCancellationRequested();
//        if (string.IsNullOrWhiteSpace(input.FirstName) || input.FirstName.Trim().Length > 100 || string.IsNullOrWhiteSpace(input.LastName) || input.LastName.Trim().Length > 100) throw Invalid("Enter a first and last name of at most 100 characters.", "FirstName");
//        if (string.IsNullOrWhiteSpace(input.Email) || input.Email.Length > 256 || !Regex.IsMatch(input.Email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$")) throw Invalid("Enter a valid email address.", "Email");
//        if (string.IsNullOrWhiteSpace(input.PhoneNumber) || input.PhoneNumber.Length > 16) throw Invalid("Enter a valid phone number.", "PhoneNumber");
//        if (string.IsNullOrWhiteSpace(input.Password) || input.Password.Length < 12 || input.Password.Length > 100) throw Invalid("Password must contain 12 to 100 characters.", "Password");
//        if (!await _roles.RoleExistsAsync(AppRoles.Customer)) throw new BusinessException(BusinessError.InvalidState, "The Customer role has not been initialized.", "لم يتم تهيئة دور العميل.");
//        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
//        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = input.Email.Trim(), Email = input.Email.Trim(), PhoneNumber = input.PhoneNumber.Trim(), FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), IsActive = true, CreatedAt = DateTime.UtcNow };
//        var created = await _users.CreateAsync(user, input.Password);
//        if (!created.Succeeded) throw IdentityFailure(created, "Unable to create the account.");
//        var added = await _users.AddToRoleAsync(user, AppRoles.Customer);
//        if (!added.Succeeded) { await _users.DeleteAsync(user); throw IdentityFailure(added, "Unable to assign the Customer role."); }
//        await tx.CommitAsync(cancellationToken);
//        return user.Id;
//    }

//    public Task SignOutAsync(CancellationToken cancellationToken = default)
//    {
//        // TODO 1: Use SignInManager to sign out of the configured application cookie scheme; do not delete the account.
//        // TODO 2: Complete without returning a success value; the MVC caller clears its session.
//        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//        throw new NotImplementedException("AuthenticationService.SignOutAsync is not implemented.");
//        //cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask;

//    }

//    //public Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default)
//    //{
//    //    // TODO 1: Validate email and query the existing active ApplicationUser via UserManager.
//    //    // TODO 2: Generate a short-lived Identity reset token and deliver an encoded HTTPS link via the team-approved email integration; never return or log the token.
//    //    // TODO 3: Return the same response for absent, disabled and eligible accounts to prevent enumeration; configure delivery before enabling this method.
//    //    // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//    //    throw new NotImplementedException("AuthenticationService.SendPasswordResetAsync is not implemented.");
//    //}
//    //public Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default)
//    //{
//    //    // Delivery is deliberately not faked: wire the approved email provider before exposing reset links.
//    //    cancellationToken.ThrowIfCancellationRequested();
//    //    throw new BusinessException(BusinessError.InvalidState, "Password recovery delivery is not configured.", "خدمة إرسال رابط استعادة كلمة المرور غير مهيأة.");
//    //}
//    public async Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default)
//    {
//        // Delivery is deliberately not faked: wire the approved email provider before exposing reset links.
//        cancellationToken.ThrowIfCancellationRequested();
//        throw new BusinessException(BusinessError.InvalidState, "Password recovery delivery is not configured.", "خدمة إرسال رابط استعادة كلمة المرور غير مهيأة.");
//        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return;
//        var user = await _users.FindByEmailAsync(email.Trim());
//        if (user is null || !user.IsActive) return;
//        var token = await _users.GeneratePasswordResetTokenAsync(user);
//        try { await _delivery.SendPasswordResetAsync(user.Email!, user.Id, token, cancellationToken); }
//        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
//        catch { /* Keep the same response for unknown, disabled and eligible accounts. Provider failures are handled by the sender's operational monitoring. */ }
//    }
//    public async Task ResetPasswordAsync(ResetPasswordDto input, CancellationToken cancellationToken = default)
//    {
//        // TODO 1: Validate Guid, token and password; load the active ApplicationUser using UserManager.
//        // TODO 2: Validate the intended reset token and reset the password with Identity; reject expired/invalid tokens safely.
//        // TODO 3: Update security stamp/revoke old sessions and outstanding credentials according to Identity policy; do not issue a new session implicitly.
//        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//        //throw new NotImplementedException("AuthenticationService.ResetPasswordAsync is not implemented.");
//        cancellationToken.ThrowIfCancellationRequested();
//        var user = await _users.FindByIdAsync(input.UserId.ToString());
//        if (user is null || !user.IsActive || string.IsNullOrWhiteSpace(input.Token)) throw Invalid("The reset link is invalid or expired.");
//        var result = await _users.ResetPasswordAsync(user, input.Token, input.Password);
//        if (!result.Succeeded) throw Invalid("The reset link is invalid or expired.");
//        await _users.UpdateSecurityStampAsync(user);
//    }

//    public async Task ChangePasswordAsync(ActorDto actor, ChangePasswordDto input, CancellationToken cancellationToken = default)
//    {
//        // TODO 1: Validate authenticated actor Guid, current password and new password; verify active ApplicationUser.
//        // TODO 2: Change only the current actor password using UserManager; reject an incorrect current password.
//        // TODO 3: Refresh security stamp and revoke old sessions; MVC signs out after success.
//        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//        var user = await ActiveActorAsync(actor, cancellationToken);
//        var result = await _users.ChangePasswordAsync(user, input.CurrentPassword, input.Password);
//        if (!result.Succeeded) throw Invalid("The current password or new password is invalid.");
//        await _users.UpdateSecurityStampAsync(user);
//    }

//    //public Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default)
//    //{
//    //    // TODO 1: Verify the authenticated active user and existing phone number using UserManager.
//    //    // TODO 2: Generate an Identity phone verification token with expiry/rate limiting; deliver to the stored phone via the team-approved provider.
//    //    // TODO 3: Never return or log the code; do not mark the phone confirmed before successful verification.
//    //    // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//    //    throw new NotImplementedException("AuthenticationService.SendPhoneCodeAsync is not implemented.");
//    //}
//    //public async Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default)
//    //{
//    //    var user = await ActiveActorAsync(actor, cancellationToken);
//    //    if (string.IsNullOrWhiteSpace(user.PhoneNumber)) throw Invalid("Add a phone number before verifying it.", "PhoneNumber");
//    //    // Identity tokens are protected and single-use by the data-protection provider. Actual SMS transport is an integration requirement.
//    //    throw new BusinessException(BusinessError.InvalidState, "SMS delivery is not configured.", "خدمة الرسائل النصية غير مهيأة.");
//    //}
//    public async Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default)
//    {
//        var user = await ActiveActorAsync(actor, cancellationToken);
//        if (string.IsNullOrWhiteSpace(user.PhoneNumber)) throw Invalid("Add a phone number before verifying it.", "PhoneNumber");
//        var now = DateTimeOffset.UtcNow;
//        if (_cache.TryGetValue<PhoneChallenge>(PhoneKey(user.Id), out var prior) && prior is not null && !prior.Used && now - prior.SentAt < TimeSpan.FromSeconds(60))
//            throw new BusinessException(BusinessError.RuleViolation, "Wait 60 seconds before requesting another code.", "انتظر 60 ثانية قبل طلب رمز جديد.");
//        var code = await _users.GenerateChangePhoneNumberTokenAsync(user, user.PhoneNumber);
//        try { await _delivery.SendPhoneCodeAsync(user.PhoneNumber, code, cancellationToken); }
//        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
//        catch { throw new BusinessException(BusinessError.InvalidState, "The verification code could not be delivered. Try again later.", "تعذر إرسال رمز التحقق. حاول لاحقاً."); }
//        _cache.Set(PhoneKey(user.Id), new PhoneChallenge(user.PhoneNumber, now), TimeSpan.FromMinutes(5));

//    }


//    //public Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default)
//    //{
//    //    // TODO 1: Validate code and authenticated active actor; load ApplicationUser and the stored phone.
//    //    // TODO 2: Validate the correct user/phone token with Identity, checking expiry and attempts.
//    //    // TODO 3: Persist PhoneNumberConfirmed only after successful verification; invalidate consumed code.
//    //    // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//    //    throw new NotImplementedException("AuthenticationService.VerifyPhoneAsync is not implemented.");
//    //}
//    //public async Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default)
//    //{
//    //    var user = await ActiveActorAsync(actor, cancellationToken);
//    //    if (string.IsNullOrWhiteSpace(code) || code.Length > 256) throw Invalid("The verification code is invalid or expired.");
//    //    var result = await _users.ChangePhoneNumberAsync(user, user.PhoneNumber!, code);
//    //    if (!result.Succeeded) throw Invalid("The verification code is invalid or expired.");
//    //}

//    public async Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default)
//    {
//        var user = await ActiveActorAsync(actor, cancellationToken);
//        if (string.IsNullOrWhiteSpace(code) || code.Length > 256) throw Invalid("The verification code is invalid or expired.");
//        if (!_cache.TryGetValue<PhoneChallenge>(PhoneKey(user.Id), out var challenge) || challenge is null) throw Invalid("The verification code is invalid or expired.");
//        await challenge.Gate.WaitAsync(cancellationToken);
//        try
//        {
//            if (challenge.Used || challenge.Phone != user.PhoneNumber || DateTimeOffset.UtcNow - challenge.SentAt > TimeSpan.FromMinutes(5) || challenge.Attempts >= 5) throw Invalid("The verification code is invalid or expired.");
//            var result = await _users.ChangePhoneNumberAsync(user, user.PhoneNumber!, code);
//            if (!result.Succeeded)
//            {
//                challenge.Attempts++;
//                var remaining = TimeSpan.FromMinutes(5) - (DateTimeOffset.UtcNow - challenge.SentAt);
//                if (remaining > TimeSpan.Zero) _cache.Set(PhoneKey(user.Id), challenge, remaining);
//                else _cache.Remove(PhoneKey(user.Id));
//                throw Invalid("The verification code is invalid or expired.");
//            }
//            challenge.Used = true;
//            _cache.Remove(PhoneKey(user.Id));
//        }
//        finally { challenge.Gate.Release(); }
//    }


//    public async Task<bool> ValidateSessionAsync(System.Security.Claims.ClaimsPrincipal principal, CancellationToken cancellationToken = default)
//    {
//        // TODO 1: Read Guid/role/stamp from the authenticated application cookie, not posted input.
//        // TODO 2: Load ApplicationUser and Identity membership; verify active account, valid security stamp and exactly one allowed role.
//        // TODO 3: Return true only for a still-valid session, otherwise false so middleware rejects it; never accept development cookies in real mode.
//        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
//        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return false;
//        var user = await _users.FindByIdAsync(id.ToString());
//        if (user is null || !user.IsActive) return false;
//        var roles = await _users.GetRolesAsync(user);
//        if (roles.Count != 1 || !AllowedRoles.Contains(roles[0], StringComparer.Ordinal)) return false;
//        var stamp = principal.FindFirstValue(_users.Options.ClaimsIdentity.SecurityStampClaimType);
//        var current = await _users.GetSecurityStampAsync(user);
//        if (!string.Equals(stamp, current, StringComparison.Ordinal)) return false;
//        return principal.FindAll(ClaimTypes.Role).Count() == 1 && principal.IsInRole(roles[0]);
//    }
//    private async Task<ApplicationUser> ActiveActorAsync(ActorDto actor, CancellationToken ct)
//    {
//        ct.ThrowIfCancellationRequested();
//        if (actor.UserId == Guid.Empty || !AllowedRoles.Contains(actor.Role, StringComparer.Ordinal)) throw new BusinessException(BusinessError.Forbidden, "Authentication is required.", "يلزم تسجيل الدخول.");
//        var user = await _users.FindByIdAsync(actor.UserId.ToString());
//        if (user is null || !user.IsActive) throw new BusinessException(BusinessError.Forbidden, "This account is unavailable.", "هذا الحساب غير متاح.");
//        var roles = await _users.GetRolesAsync(user);
//        if (roles.Count != 1 || roles[0] != actor.Role) throw new BusinessException(BusinessError.Forbidden, "The account role is invalid.", "دور الحساب غير صالح.");
//        return user;
//    }
//    private static UserDto Project(ApplicationUser u, string role) => new(u.Id, u.FirstName, u.LastName, u.Email ?? "", u.PhoneNumber ?? "", role, u.IsActive, u.PhoneNumberConfirmed);
//    private static BusinessException Invalid(string message, string? field = null) => new(BusinessError.Validation, message, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
//    private static string PhoneKey(Guid id) => $"identity:phone:{id:N}";

//    private static BusinessException IdentityFailure(IdentityResult result, string fallback)
//    {
//        var codes = result.Errors.Select(e => e.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
//        if (codes.Contains("DuplicateEmail") || codes.Contains("DuplicateUserName")) return Invalid("An account with this email already exists.", "Email");
//        if (codes.Any(c => c.Contains("Password", StringComparison.OrdinalIgnoreCase))) return Invalid("The password does not meet the security requirements.", "Password");
//        return Invalid(fallback);
//    }

//}