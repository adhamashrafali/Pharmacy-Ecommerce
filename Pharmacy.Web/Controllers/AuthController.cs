using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;
using BllAuthenticationService = Pharmacy.BLL.Interfaces.IAuthenticationService;

namespace Pharmacy.Web.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class AuthController(
    BllAuthenticationService authentication,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    UiText ui,
    DevelopmentIdentityDelivery? outbox = null) : Controller
{
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static string Landing(string role) => role == AppRoles.Customer ? "/Account" : $"/{role}/Dashboard";

    [HttpGet] public IActionResult Login(string? returnUrl) => View(new LoginVm { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    [HttpPost]
    public async Task<IActionResult> Login(LoginVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        var destination = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : null;
        try
        {
            var account = await authentication.SignInAsync(new LoginDto(model.Email, model.Password, model.RememberMe), cancellationToken);
            var user = await users.FindByIdAsync(account.Id.ToString());
            if (user is null || !user.IsActive) throw new BusinessException(BusinessError.Validation, "Invalid credentials.", "تعذر تسجيل الدخول.");
            HttpContext.Session.Clear();
            await signIn.SignInAsync(user, model.RememberMe);
            destination ??= Landing(account.Role);
            return LocalRedirect(destination);
        }
        catch (BusinessException)
        {
            ModelState.AddModelError("", ui.T("تعذر تسجيل الدخول. تحقق من البيانات أو حاول لاحقاً.", "Unable to sign in. Check your credentials or try again later."));
            return View(model);
        }
    }

    [HttpGet] public IActionResult Register() => View(new RegistrationVm());
    [HttpPost]
    public async Task<IActionResult> Register(RegistrationVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            await authentication.RegisterCustomerAsync(new RegisterCustomerDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password), cancellationToken);
            TempData["Message"] = ui.T("تم إنشاء حساب العميل. سجل الدخول.", "Customer account created. Please sign in.");
            return RedirectToAction(nameof(Login));
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return View(model);
        }
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        HttpContext.Session.Clear();
        await authentication.SignOutAsync(cancellationToken);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet] public IActionResult ForgotPassword() => View(new ForgotPasswordVm());
    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        await authentication.SendPasswordResetAsync(model.Email, cancellationToken);
        // The same notice is shown whether or not the account exists or is eligible.
        ViewData["Notice"] = ui.T("إذا كان الحساب مؤهلاً، فسيُرسل رابط الاستعادة.", "If the account is eligible, a recovery link will be sent.");
        return View(model);
    }

    [HttpGet] public IActionResult ResetPassword(Guid userId, string? token) =>
        View(new ResetPasswordVm { UserId = userId, Token = token ?? "" });

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            await authentication.ResetPasswordAsync(new ResetPasswordDto(model.UserId, model.Token, model.Password), cancellationToken);
            TempData["Message"] = ui.T("تم تغيير كلمة المرور. سجل الدخول.", "Password reset. Please sign in.");
            return RedirectToAction(nameof(Login));
        }
        catch (BusinessException ex)
        {
            if (ex.Field == "Password") ModelState.AddModelError(nameof(model.Password), ui.T(ex.MessageAr, ex.Message));
            else ModelState.AddModelError("", ui.T("الرابط غير صالح أو انتهت صلاحيته", "The link is invalid or expired"));
            return View(model);
        }
    }

    [HttpGet, Authorize] public IActionResult ChangePassword() => View(new ChangePasswordVm());

    [HttpPost, Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try { await authentication.ChangePasswordAsync(User.ToActor(), new ChangePasswordDto(model.CurrentPassword, model.Password), cancellationToken); }
        catch (BusinessException ex)
        {
            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
            return View(model);
        }
        HttpContext.Session.Clear();
        await authentication.SignOutAsync(cancellationToken);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> PhoneVerification(string? returnUrl, CancellationToken cancellationToken)
    {
        ViewData["PhoneVerified"] = await authentication.IsPhoneVerifiedAsync(User.ToActor(), cancellationToken);
        return View(new PhoneVerificationVm { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    //[HttpPost, Authorize]
    //public async Task<IActionResult> SendPhoneCode(string? returnUrl, CancellationToken cancellationToken)
    //{
    //    try
    //    {
    //        await authentication.SendPhoneCodeAsync(User.ToActor(), cancellationToken);
    //        TempData["Message"] = ui.T("تم إرسال رمز التحقق.", "A verification code was sent.");
    //    }
    //    catch (BusinessException ex) { TempData["Message"] = ui.T(ex.MessageAr, ex.Message); }
    //    return RedirectToAction(nameof(PhoneVerification), new { returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    //}
    [HttpPost, Authorize]
    public async Task<IActionResult> SendPhoneCode(string? returnUrl, CancellationToken cancellationToken)
    {
        try
        {
            await authentication.SendPhoneCodeAsync(User.ToActor(), cancellationToken);

            // Development only: show the code that was "sent" (outbox is null outside Development).
            var phone = (await users.FindByIdAsync(UserId.ToString()))?.PhoneNumber;
            if (phone is not null && outbox?.LastSms(phone) is { } text) TempData["DemoPhoneCode"] = text;

            TempData["Message"] = ui.T("تم إرسال رمز التحقق.", "A verification code was sent.");
        }
        catch (BusinessException ex) { TempData["Message"] = ui.T(ex.MessageAr, ex.Message); }
        return RedirectToAction(nameof(PhoneVerification), new { returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> PhoneVerification(PhoneVerificationVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            await authentication.VerifyPhoneAsync(User.ToActor(), model.Code, cancellationToken);
            // Verifying rotates the Identity security stamp (which also kills the used code). Re-issue the cookie so this
            // session is not rejected by the per-request session validation and the user stays signed in.
            var user = await users.FindByIdAsync(UserId.ToString());
            if (user is not null) await signIn.RefreshSignInAsync(user);
            TempData["Message"] = ui.T("تم تأكيد الهاتف", "Phone verified");
            if (Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl!);
            return RedirectToAction(nameof(PhoneVerification));
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError("", ui.T(ex.MessageAr, ex.Message));
            ViewData["PhoneVerified"] = false;
            return View(model);
        }
    }

    public IActionResult AccessDenied() { Response.StatusCode = 403; return View(); }
}
