using System.Security.Claims;
using Pharmacy.BLL.DTOs;

namespace Pharmacy.Web.Services;

public static class ClaimsExtensions
{
    /// <summary>Builds the service actor from the authenticated cookie claims. The services re-verify it against the database.</summary>
    public static ActorDto ToActor(this ClaimsPrincipal user)
    {
        var id = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : Guid.Empty;
        var roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        return new ActorDto(id, roles.Count == 1 ? roles[0] : "");
    }
}
