using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Pharmacy.DAL.Entities;

namespace Pharmacy.Web.Services;

/// <summary>Shows the first name in the layout (the Name claim) instead of the email address, as the development accounts did.</summary>
public sealed class PharmacyClaimsPrincipalFactory(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole<Guid>> roleManager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        foreach (var claim in identity.FindAll(ClaimTypes.Name).ToList()) identity.RemoveClaim(claim);
        identity.AddClaim(new Claim(ClaimTypes.Name, user.FirstName));
        return identity;
    }
}
