using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Options;
using Pharmacy.BLL.Configuration;
using Pharmacy.BLL.Exceptions;
using Pharmacy.DAL.Entities;
using Pharmacy.Web.Models;
using Pharmacy.Web.Services;
using BllAuthenticationService = Pharmacy.BLL.Interfaces.IAuthenticationService;

namespace Pharmacy.Web.Filters;

/// <summary>
/// Sends a Customer with an unverified phone to the verification page (and back afterwards) before an order,
/// prescription or product request is submitted. Controlled by Identity:RequireVerifiedPhoneForOrders.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RequireVerifiedPhoneAttribute : ActionFilterAttribute
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var services = http.RequestServices;
        var user = http.User;

        if (user.Identity?.IsAuthenticated == true && user.IsInRole(AppRoles.Customer)
            && services.GetRequiredService<IOptions<IdentityPolicyOptions>>().Value.RequireVerifiedPhoneForOrders
            && !await IsVerifiedAsync(services, user, http.RequestAborted))
        {
            var ui = services.GetRequiredService<UiText>();
            services.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(http)["Message"] =
                ui.T("أكّد رقم هاتفك قبل إرسال الطلب.", "Verify your phone number before placing an order or request.");
            var returnUrl = http.Request.Path.Value + http.Request.QueryString.Value;
            context.Result = new RedirectToActionResult("PhoneVerification", "Auth", new { area = "", returnUrl });
            return;
        }
        await next();
    }

    private static async Task<bool> IsVerifiedAsync(IServiceProvider services, System.Security.Claims.ClaimsPrincipal user, CancellationToken ct)
    {
        var actor = user.ToActor();
        if (services.GetService<DevelopmentAccounts>() is { } demo) return demo.Find(actor.UserId)?.PhoneNumberConfirmed == true;
        try { return await services.GetRequiredService<BllAuthenticationService>().IsPhoneVerifiedAsync(actor, ct); }
        catch (BusinessException) { return false; }
    }
}
