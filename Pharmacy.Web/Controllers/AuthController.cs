using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using System.Security.Claims;

namespace Pharmacy.Web.Controllers;

[AutoValidateAntiforgeryToken]
public sealed class AuthController(IHostEnvironment environment, IServiceProvider services, UiText ui):Controller
{
    private DevelopmentAccounts Accounts => services.GetRequiredService<DevelopmentAccounts>();
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
    {
        if(!environment.IsDevelopment() && context.ActionDescriptor.RouteValues["action"]!=nameof(AccessDenied))
        { Response.StatusCode=503;context.Result=View("Unavailable"); }
        base.OnActionExecuting(context);
    }
    public static string Landing(string role) => role==AppRoles.Customer?"/Account":$"/{role}/Dashboard";
    [HttpGet] public IActionResult Login(string? returnUrl)=>View(new LoginVm{ReturnUrl=Url.IsLocalUrl(returnUrl)?returnUrl:null});
    [HttpPost] public async Task<IActionResult> Login(LoginVm model)
    {
        if(!ModelState.IsValid)return View(model);
        var principal=Accounts.Login(model.Email,model.Password);
        if(principal==null){ModelState.AddModelError("",ui.T("تعذر تسجيل الدخول. تحقق من البيانات أو حاول لاحقاً.","Unable to sign in. Check your credentials or try again later."));return View(model);}
        HttpContext.Session.Clear();
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,principal,new AuthenticationProperties{IsPersistent=model.RememberMe});
        return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl)?model.ReturnUrl!:Landing(principal.FindFirstValue(ClaimTypes.Role)!));
    }
    [HttpGet] public IActionResult Register()=>View(new RegistrationVm());
    [HttpPost] public IActionResult Register(RegistrationVm model)
    {
        if(!ModelState.IsValid)return View(model);
        if(Accounts.Add(model,AppRoles.Customer)==null){ModelState.AddModelError("",ui.T("تعذر إنشاء الحساب بهذه البيانات","Unable to create an account with these details"));return View(model);}
        TempData["Message"]=ui.T("تم إنشاء حساب العميل. سجل الدخول.","Customer account created. Please sign in.");return RedirectToAction(nameof(Login));
    }
    [HttpPost,Authorize] public async Task<IActionResult> Logout(){HttpContext.Session.Clear();await HttpContext.SignOutAsync();return RedirectToAction(nameof(Login));}
    [HttpGet] public IActionResult ForgotPassword()=>View(new ForgotPasswordVm());
    [HttpPost] public IActionResult ForgotPassword(ForgotPasswordVm model)
    {
        if(!ModelState.IsValid)return View(model);
        if(Accounts.FindEmail(model.Email) is Guid id && Accounts.Issue(id,"reset") is string token)
            ViewData["DemoResetUrl"]=Url.Action(nameof(ResetPassword),new{userId=id,token});
        ViewData["Notice"]=ui.T("إذا كان الحساب مؤهلاً، فسيُرسل رابط الاستعادة.","If the account is eligible, a recovery link will be sent.");return View(model);
    }
    [HttpGet] public IActionResult ResetPassword(Guid userId,string? token)=>View(new ResetPasswordVm{UserId=userId,Token=token??""});
    [HttpPost] public IActionResult ResetPassword(ResetPasswordVm model)
    {
        if(!ModelState.IsValid)return View(model);
        if(!Accounts.Reset(model.UserId,model.Token,model.Password)){ModelState.AddModelError("",ui.T("الرابط غير صالح أو انتهت صلاحيته","The link is invalid or expired"));return View(model);}
        TempData["Message"]=ui.T("تم تغيير كلمة المرور. سجل الدخول.","Password reset. Please sign in.");return RedirectToAction(nameof(Login));
    }
    [HttpGet,Authorize] public IActionResult ChangePassword()=>View(new ChangePasswordVm());
    [HttpPost,Authorize] public async Task<IActionResult> ChangePassword(ChangePasswordVm model)
    {
        if(!ModelState.IsValid)return View(model);
        if(!Accounts.Change(UserId,model.CurrentPassword,model.Password)){ModelState.AddModelError("",ui.T("كلمة المرور الحالية غير صحيحة","Current password is incorrect"));return View(model);}
        HttpContext.Session.Clear();await HttpContext.SignOutAsync();return RedirectToAction(nameof(Login));
    }
    [HttpGet,Authorize] public IActionResult PhoneVerification()=>View(new PhoneVerificationVm());
    [HttpPost,Authorize] public IActionResult SendPhoneCode(){TempData["DemoPhoneCode"]=Accounts.Issue(UserId,"phone");return RedirectToAction(nameof(PhoneVerification));}
    [HttpPost,Authorize] public IActionResult PhoneVerification(PhoneVerificationVm model)
    {
        if(!ModelState.IsValid)return View(model);
        if(!Accounts.VerifyPhone(UserId,model.Code)){ModelState.AddModelError("",ui.T("الرمز غير صالح أو انتهت صلاحيته. اطلب رمزاً جديداً.","Invalid or expired code. Request a new code."));return View(model);}
        TempData["Message"]=ui.T("تم تأكيد الهاتف","Phone verified");return RedirectToAction(nameof(PhoneVerification));
    }
    public IActionResult AccessDenied(){Response.StatusCode=403;return View();}
}
