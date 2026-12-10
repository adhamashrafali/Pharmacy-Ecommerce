using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
    IServiceProvider services,
    BllAuthenticationService authentication,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    UiText ui) : Controller
{
    // Present only when Identity:UseDevelopmentAccounts=true in Development (database-free mock accounts).
    private DevelopmentAccounts? DemoAccounts => services.GetService<DevelopmentAccounts>();
    // Present only in Development: shows the SMS text / reset link instead of sending anything.
    private DevelopmentIdentityDelivery? DevOutbox => services.GetService<DevelopmentIdentityDelivery>();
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
            if (DemoAccounts is { } demo)
            {
                var principal = demo.Login(model.Email, model.Password);
                if (principal is null) throw new BusinessException(BusinessError.Validation, "Invalid credentials.", "تعذر تسجيل الدخول.");
                HttpContext.Session.Clear();
                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties { IsPersistent = model.RememberMe });
                destination ??= Landing(principal.FindFirstValue(ClaimTypes.Role)!);
            }
            else
            {
                var account = await authentication.SignInAsync(new LoginDto(model.Email, model.Password, model.RememberMe), cancellationToken);
                var user = await users.FindByIdAsync(account.Id.ToString());
                if (user is null || !user.IsActive) throw new BusinessException(BusinessError.Validation, "Invalid credentials.", "تعذر تسجيل الدخول.");
                // The guest cart/checkout state lives in the session; it is discarded so the account's own data is what the user sees.
                HttpContext.Session.Clear();
                await signIn.SignInAsync(user, model.RememberMe);
                destination ??= Landing(account.Role);
            }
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
            if (DemoAccounts is { } demo)
            {
                if (demo.Add(model, AppRoles.Customer) is null) throw new BusinessException(BusinessError.Validation, "Unable to register.", "تعذر إنشاء الحساب.");
            }
            else
            {
                await authentication.RegisterCustomerAsync(new RegisterCustomerDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password), cancellationToken);
            }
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
        if (DemoAccounts is not null) await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        else await authentication.SignOutAsync(cancellationToken);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet] public IActionResult ForgotPassword() => View(new ForgotPasswordVm());
    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        if (DemoAccounts is { } demo)
        {
            if (demo.FindEmail(model.Email) is Guid id && demo.Issue(id, "reset") is string token)
                ViewData["DemoResetUrl"] = Url.Action(nameof(ResetPassword), new { userId = id, token });
        }
        else
        {
            await authentication.SendPasswordResetAsync(model.Email, cancellationToken);
            if (DevOutbox?.LastResetLink(model.Email.Trim()) is { } link) ViewData["DemoResetUrl"] = link;   // Development only
        }
        // The same notice is shown whether or not the account exists or is eligible.
        ViewData["Notice"] = ui.T("إذا كان الحساب مؤهلاً، فسيُرسل رابط الاستعادة.", "If the account is eligible, a recovery link will be sent.");
        return View(model);
    }

    [HttpGet] public IActionResult ResetPassword(Guid userId, string? token) => View(new ResetPasswordVm { UserId = userId, Token = token ?? "" });
    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            if (DemoAccounts is { } demo)
            {
                if (!demo.Reset(model.UserId, model.Token, model.Password)) throw new BusinessException(BusinessError.Validation, "Invalid reset link.", "رابط الاستعادة غير صالح.");
            }
            else await authentication.ResetPasswordAsync(new ResetPasswordDto(model.UserId, model.Token, model.Password), cancellationToken);
            TempData["Message"] = ui.T("تم تغيير كلمة المرور. سجل الدخول.", "Password reset. Please sign in.");
            return RedirectToAction(nameof(Login));
        }
        catch (BusinessException ex)
        {
            // Password-policy problems are shown on the password field; everything else is the generic expired-link message.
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
        if (DemoAccounts is { } demo)
        {
            if (!demo.Change(UserId, model.CurrentPassword, model.Password)) { ModelState.AddModelError("", ui.T("كلمة المرور الحالية غير صحيحة", "Current password is incorrect")); return View(model); }
            HttpContext.Session.Clear(); await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
        else
        {
            try { await authentication.ChangePasswordAsync(User.ToActor(), new ChangePasswordDto(model.CurrentPassword, model.Password), cancellationToken); }
            catch (BusinessException ex)
            {
                ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
                return View(model);
            }
            HttpContext.Session.Clear(); await authentication.SignOutAsync(cancellationToken);
        }
        return RedirectToAction(nameof(Login));
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> PhoneVerification(string? returnUrl, CancellationToken cancellationToken)
    {
        ViewData["PhoneVerified"] = DemoAccounts is { } demo ? demo.Find(UserId)?.PhoneNumberConfirmed : (await users.FindByIdAsync(UserId.ToString()))?.PhoneNumberConfirmed;
        return View(new PhoneVerificationVm { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> SendPhoneCode(string? returnUrl, CancellationToken cancellationToken)
    {
        try
        {
            if (DemoAccounts is { } demo)
            {
                var code = demo.Issue(UserId, "phone");
                if (code is null) throw new BusinessException(BusinessError.RuleViolation, "Wait 60 seconds before requesting another code.", "انتظر 60 ثانية قبل طلب رمز جديد.");
                TempData["DemoPhoneCode"] = code;
            }
            else
            {
                await authentication.SendPhoneCodeAsync(User.ToActor(), cancellationToken);
                var phone = (await users.FindByIdAsync(UserId.ToString()))?.PhoneNumber;
                if (phone is not null && DevOutbox?.LastSms(phone) is { } text) TempData["DemoPhoneCode"] = text;   // Development only
            }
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
            if (DemoAccounts is { } demo)
            {
                if (!demo.VerifyPhone(UserId, model.Code)) throw new BusinessException(BusinessError.Validation, "Invalid code.", "رمز التحقق غير صالح.");
            }
            else
            {
                await authentication.VerifyPhoneAsync(User.ToActor(), model.Code, cancellationToken);
                // Verifying rotates the Identity security stamp (which also kills the used code). Re-issue the cookie so this
                // session is not rejected by the per-request session validation and the user stays signed in.
                var user = await users.FindByIdAsync(UserId.ToString());
                if (user is not null) await signIn.RefreshSignInAsync(user);
            }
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



//using Microsoft.AspNetCore.Authentication;
//using Microsoft.AspNetCore.Authentication.Cookies;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Entities;
//using Pharmacy.Web.Models;
//using Pharmacy.Web.Services;
//using System.Security.Claims;
//using BllAuthenticationService = Pharmacy.BLL.Interfaces.IAuthenticationService;

//namespace Pharmacy.Web.Controllers;

//[AutoValidateAntiforgeryToken]
//public sealed class AuthController(
//    IHostEnvironment environment,
//    IServiceProvider services,
//    BllAuthenticationService authentication,
//    UserManager<ApplicationUser> users,
//    SignInManager<ApplicationUser> signIn,
//    UiText ui) : Controller
//{
//    private DevelopmentAccounts? DemoAccounts => environment.IsDevelopment() ? services.GetService<DevelopmentAccounts>() : null;
//    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
//    public static string Landing(string role) => role == AppRoles.Customer ? "/Account" : $"/{role}/Dashboard";

//    [HttpGet] public IActionResult Login(string? returnUrl) => View(new LoginVm { ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null });
//    [HttpPost]
//    public async Task<IActionResult> Login(LoginVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        var destination = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : null;
//        try
//        {
//            if (DemoAccounts is { } demo)
//            {
//                var principal = demo.Login(model.Email, model.Password);
//                if (principal is null) throw new BusinessException(BusinessError.Validation, "Invalid credentials.", "تعذر تسجيل الدخول.");
//                HttpContext.Session.Clear();
//                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties { IsPersistent = model.RememberMe });
//                destination ??= Landing(principal.FindFirstValue(ClaimTypes.Role)!);
//            }
//            else
//            {
//                var account = await authentication.SignInAsync(new LoginDto(model.Email, model.Password, model.RememberMe), cancellationToken);
//                var user = await users.FindByIdAsync(account.Id.ToString());
//                if (user is null || !user.IsActive) throw new BusinessException(BusinessError.Validation, "Invalid credentials.", "تعذر تسجيل الدخول.");
//                HttpContext.Session.Clear(); // Discard any pre-authentication guest checkout state after sign-in.
//                await signIn.SignInAsync(user, model.RememberMe);
//                destination ??= Landing(account.Role);
//            }
//            return LocalRedirect(destination);
//        }
//        catch (BusinessException)
//        {
//            ModelState.AddModelError("", ui.T("تعذر تسجيل الدخول. تحقق من البيانات أو حاول لاحقاً.", "Unable to sign in. Check your credentials or try again later."));
//            return View(model);
//        }
//    }

//    [HttpGet] public IActionResult Register() => View(new RegistrationVm());
//    [HttpPost]
//    public async Task<IActionResult> Register(RegistrationVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        try
//        {
//            if (DemoAccounts is { } demo)
//            {
//                if (demo.Add(model, AppRoles.Customer) is null) throw new BusinessException(BusinessError.Validation, "Unable to register.", "تعذر إنشاء الحساب.");
//            }
//            else
//            {
//                await authentication.RegisterCustomerAsync(new RegisterCustomerDto(model.FirstName, model.LastName, model.Email, model.PhoneNumber, model.Password), cancellationToken);
//            }
//            TempData["Message"] = ui.T("تم إنشاء حساب العميل. سجل الدخول.", "Customer account created. Please sign in.");
//            return RedirectToAction(nameof(Login));
//        }
//        catch (BusinessException ex)
//        {
//            ModelState.AddModelError(ex.Field ?? "", ui.T(ex.MessageAr, ex.Message));
//            return View(model);
//        }
//    }

//    [HttpPost, Authorize]
//    public async Task<IActionResult> Logout()
//    {
//        HttpContext.Session.Clear();
//        if (DemoAccounts is not null) await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
//        else await signIn.SignOutAsync();
//        return RedirectToAction(nameof(Login));
//    }

//    [HttpGet] public IActionResult ForgotPassword() => View(new ForgotPasswordVm());
//    [HttpPost]
//    [HttpPost]
//    public async Task<IActionResult> ForgotPassword(ForgotPasswordVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        if (DemoAccounts is { } demo)
//        {
//            if (demo.FindEmail(model.Email) is Guid id && demo.Issue(id, "reset") is string token)
//                ViewData["DemoResetUrl"] = Url.Action(nameof(ResetPassword), new { userId = id, token });
//        }
//        else await authentication.SendPasswordResetAsync(model.Email, cancellationToken);
//        ViewData["Notice"] = ui.T("إذا كان الحساب مؤهلاً، فسيُرسل رابط الاستعادة.", "If the account is eligible, a recovery link will be sent.");
//        return View(model);
//    }

//    [HttpGet] public IActionResult ResetPassword(Guid userId, string? token) => View(new ResetPasswordVm { UserId = userId, Token = token ?? "" });
//    [HttpPost]
//    public async Task<IActionResult> ResetPassword(ResetPasswordVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        try
//        {
//            if (DemoAccounts is { } demo)
//            {
//                if (!demo.Reset(model.UserId, model.Token, model.Password)) throw new BusinessException(BusinessError.Validation, "Invalid reset link.", "رابط الاستعادة غير صالح.");
//            }
//            else await authentication.ResetPasswordAsync(new ResetPasswordDto(model.UserId, model.Token, model.Password), cancellationToken);
//            TempData["Message"] = ui.T("تم تغيير كلمة المرور. سجل الدخول.", "Password reset. Please sign in.");
//            return RedirectToAction(nameof(Login));
//        }
//        catch (BusinessException)
//        {
//            ModelState.AddModelError("", ui.T("الرابط غير صالح أو انتهت صلاحيته", "The link is invalid or expired"));
//            return View(model);
//        }
//    }

//    [HttpGet, Authorize] public IActionResult ChangePassword() => View(new ChangePasswordVm());
//    [HttpPost, Authorize]
//    public async Task<IActionResult> ChangePassword(ChangePasswordVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        if (DemoAccounts is { } demo)
//        {
//            if (!demo.Change(UserId, model.CurrentPassword, model.Password)) { ModelState.AddModelError("", ui.T("كلمة المرور الحالية غير صحيحة", "Current password is incorrect")); return View(model); }
//            HttpContext.Session.Clear(); await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
//        }
//        else
//        {
//            try { await authentication.ChangePasswordAsync(CurrentActor(), new ChangePasswordDto(model.CurrentPassword, model.Password), cancellationToken); }
//            catch (BusinessException) { ModelState.AddModelError("", ui.T("كلمة المرور الحالية غير صحيحة", "Current password is incorrect")); return View(model); }
//            HttpContext.Session.Clear(); await signIn.SignOutAsync();
//        }
//        return RedirectToAction(nameof(Login));
//    }

//    [HttpGet, Authorize]
//    public async Task<IActionResult> PhoneVerification(CancellationToken cancellationToken)
//    {
//        ViewData["PhoneVerified"] = DemoAccounts is { } demo ? demo.Find(UserId)?.PhoneNumberConfirmed : (await users.FindByIdAsync(UserId.ToString()))?.PhoneNumberConfirmed;
//        return View(new PhoneVerificationVm());
//    }
//    [HttpPost, Authorize]
//    public async Task<IActionResult> SendPhoneCode(CancellationToken cancellationToken)
//    {
//        try
//        {
//            if (DemoAccounts is { } demo)
//            {
//                var code = demo.Issue(UserId, "phone");
//                if (code is null) throw new BusinessException(BusinessError.RuleViolation, "Wait 60 seconds before requesting another code.", "انتظر 60 ثانية قبل طلب رمز جديد.");
//                TempData["DemoPhoneCode"] = code;
//            }
//            else await authentication.SendPhoneCodeAsync(CurrentActor(), cancellationToken);
//            TempData["Message"] = ui.T("تم إرسال رمز التحقق.", "A verification code was sent.");
//        }
//        catch (BusinessException ex) { TempData["Message"] = ui.T(ex.MessageAr, ex.Message); }
//        return RedirectToAction(nameof(PhoneVerification));
//    }
//    [HttpPost]
//    public async Task<IActionResult> PhoneVerification(PhoneVerificationVm model, CancellationToken cancellationToken)
//    {
//        if (!ModelState.IsValid) return View(model);
//        try
//        {
//            if (DemoAccounts is { } demo)
//            {
//                if (!demo.VerifyPhone(UserId, model.Code)) throw new BusinessException(BusinessError.Validation, "Invalid code.", "رمز التحقق غير صالح.");
//            }
//            else await authentication.VerifyPhoneAsync(CurrentActor(), model.Code, cancellationToken);
//            TempData["Message"] = ui.T("تم تأكيد الهاتف", "Phone verified");
//            return RedirectToAction(nameof(PhoneVerification));
//        }
//        catch (BusinessException)
//        {
//            ModelState.AddModelError("", ui.T("الرمز غير صالح أو انتهت صلاحيته. اطلب رمزاً جديداً.", "Invalid or expired code. Request a new code."));
//            ViewData["PhoneVerified"] = false;
//            return View(model);
//        }
//    }

//    public IActionResult AccessDenied() { Response.StatusCode = 403; return View(); }
//    private ActorDto CurrentActor() => new(UserId, User.FindFirstValue(ClaimTypes.Role)!);
//}
////using Microsoft.AspNetCore.Authentication;
////using Microsoft.AspNetCore.Authentication.Cookies;
////using Microsoft.AspNetCore.Authorization;
////using Microsoft.AspNetCore.Mvc;
////using Pharmacy.DAL.Entities;
////using Pharmacy.Web.Models;
////using Pharmacy.Web.Services;
////using System.Security.Claims;

////namespace Pharmacy.Web.Controllers;

////[AutoValidateAntiforgeryToken]
////public sealed class AuthController(IHostEnvironment environment, IServiceProvider services, UiText ui):Controller
////{
////    private DevelopmentAccounts Accounts => services.GetRequiredService<DevelopmentAccounts>();
////    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
////    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
////    {
////        if(!environment.IsDevelopment() && context.ActionDescriptor.RouteValues["action"]!=nameof(AccessDenied))
////        { Response.StatusCode=503;context.Result=View("Unavailable"); }
////        base.OnActionExecuting(context);
////    }
////    public static string Landing(string role) => role==AppRoles.Customer?"/Account":$"/{role}/Dashboard";
////    [HttpGet] public IActionResult Login(string? returnUrl)=>View(new LoginVm{ReturnUrl=Url.IsLocalUrl(returnUrl)?returnUrl:null});
////    [HttpPost] public async Task<IActionResult> Login(LoginVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        var principal=Accounts.Login(model.Email,model.Password);
////        if(principal==null){ModelState.AddModelError("",ui.T("تعذر تسجيل الدخول. تحقق من البيانات أو حاول لاحقاً.","Unable to sign in. Check your credentials or try again later."));return View(model);}
////        HttpContext.Session.Clear();
////        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,principal,new AuthenticationProperties{IsPersistent=model.RememberMe});
////        return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl)?model.ReturnUrl!:Landing(principal.FindFirstValue(ClaimTypes.Role)!));
////    }
////    [HttpGet] public IActionResult Register()=>View(new RegistrationVm());
////    [HttpPost] public IActionResult Register(RegistrationVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        if(Accounts.Add(model,AppRoles.Customer)==null){ModelState.AddModelError("",ui.T("تعذر إنشاء الحساب بهذه البيانات","Unable to create an account with these details"));return View(model);}
////        TempData["Message"]=ui.T("تم إنشاء حساب العميل. سجل الدخول.","Customer account created. Please sign in.");return RedirectToAction(nameof(Login));
////    }
////    [HttpPost,Authorize] public async Task<IActionResult> Logout(){HttpContext.Session.Clear();await HttpContext.SignOutAsync();return RedirectToAction(nameof(Login));}
////    [HttpGet] public IActionResult ForgotPassword()=>View(new ForgotPasswordVm());
////    [HttpPost] public IActionResult ForgotPassword(ForgotPasswordVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        if(Accounts.FindEmail(model.Email) is Guid id && Accounts.Issue(id,"reset") is string token)
////            ViewData["DemoResetUrl"]=Url.Action(nameof(ResetPassword),new{userId=id,token});
////        ViewData["Notice"]=ui.T("إذا كان الحساب مؤهلاً، فسيُرسل رابط الاستعادة.","If the account is eligible, a recovery link will be sent.");return View(model);
////    }
////    [HttpGet] public IActionResult ResetPassword(Guid userId,string? token)=>View(new ResetPasswordVm{UserId=userId,Token=token??""});
////    [HttpPost] public IActionResult ResetPassword(ResetPasswordVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        if(!Accounts.Reset(model.UserId,model.Token,model.Password)){ModelState.AddModelError("",ui.T("الرابط غير صالح أو انتهت صلاحيته","The link is invalid or expired"));return View(model);}
////        TempData["Message"]=ui.T("تم تغيير كلمة المرور. سجل الدخول.","Password reset. Please sign in.");return RedirectToAction(nameof(Login));
////    }
////    [HttpGet,Authorize] public IActionResult ChangePassword()=>View(new ChangePasswordVm());
////    [HttpPost,Authorize] public async Task<IActionResult> ChangePassword(ChangePasswordVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        if(!Accounts.Change(UserId,model.CurrentPassword,model.Password)){ModelState.AddModelError("",ui.T("كلمة المرور الحالية غير صحيحة","Current password is incorrect"));return View(model);}
////        HttpContext.Session.Clear();await HttpContext.SignOutAsync();return RedirectToAction(nameof(Login));
////    }
////    [HttpGet,Authorize] public IActionResult PhoneVerification()=>View(new PhoneVerificationVm());
////    [HttpPost,Authorize] public IActionResult SendPhoneCode(){TempData["DemoPhoneCode"]=Accounts.Issue(UserId,"phone");return RedirectToAction(nameof(PhoneVerification));}
////    [HttpPost,Authorize] public IActionResult PhoneVerification(PhoneVerificationVm model)
////    {
////        if(!ModelState.IsValid)return View(model);
////        if(!Accounts.VerifyPhone(UserId,model.Code)){ModelState.AddModelError("",ui.T("الرمز غير صالح أو انتهت صلاحيته. اطلب رمزاً جديداً.","Invalid or expired code. Request a new code."));return View(model);}
////        TempData["Message"]=ui.T("تم تأكيد الهاتف","Phone verified");return RedirectToAction(nameof(PhoneVerification));
////    }
////    public IActionResult AccessDenied(){Response.StatusCode=403;return View();}
////}
