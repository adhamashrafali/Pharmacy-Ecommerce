using System.Security.Claims;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.Web.Models;

namespace Pharmacy.Web.Services;

/// <summary>Driver lookups for assignment screens. Uses the real <see cref="IUserService"/>.</summary>
public interface IDriverDirectory
{
    Task<IReadOnlyList<UserSummaryVm>> ActiveDriversAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
    Task<UserSummaryVm?> FindAsync(ClaimsPrincipal user, Guid id, CancellationToken cancellationToken = default);
}

public sealed class DriverDirectory(IUserService users) : IDriverDirectory
{
    public async Task<IReadOnlyList<UserSummaryVm>> ActiveDriversAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var drivers = await users.ActiveDriversAsync(user.ToActor(), null, cancellationToken);
        return drivers.Select(d => new UserSummaryVm(d.Id, d.FirstName, d.LastName, d.Email, d.PhoneNumber, d.Role, d.IsActive, d.PhoneNumberConfirmed)).ToList();
    }

    public async Task<UserSummaryVm?> FindAsync(ClaimsPrincipal user, Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            var d = await users.FindDriverAsync(user.ToActor(), id, cancellationToken);
            return d is null ? null : new UserSummaryVm(d.Id, d.FirstName, d.LastName, d.Email, d.PhoneNumber, d.Role, d.IsActive, d.PhoneNumberConfirmed);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return null; }
    }
}
