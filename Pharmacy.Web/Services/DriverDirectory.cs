using System.Security.Claims;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.Web.Models;

namespace Pharmacy.Web.Services;

/// <summary>Driver lookups for assignment screens. Uses the real <see cref="IUserService"/>, or the mock accounts when they are enabled.</summary>
public interface IDriverDirectory
{
    Task<IReadOnlyList<UserSummaryVm>> ActiveDriversAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);
    Task<UserSummaryVm?> FindAsync(ClaimsPrincipal user, Guid id, CancellationToken cancellationToken = default);
}

public sealed class DriverDirectory(IUserService users, DevelopmentAccounts? demo = null) : IDriverDirectory
{
    public async Task<IReadOnlyList<UserSummaryVm>> ActiveDriversAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (demo is not null) return demo.List("Driver").Where(d => d.IsActive).ToList();
        var drivers = await users.ActiveDriversAsync(user.ToActor(), null, cancellationToken);
        return drivers.Select(d => new UserSummaryVm(d.Id, d.FirstName, d.LastName, d.Email, d.PhoneNumber, d.Role, d.IsActive, d.PhoneNumberConfirmed)).ToList();
    }

    public async Task<UserSummaryVm?> FindAsync(ClaimsPrincipal user, Guid id, CancellationToken cancellationToken = default)
    {
        if (demo is not null) return demo.Find(id);
        try
        {
            var d = await users.FindDriverAsync(user.ToActor(), id, cancellationToken);
            return d is null ? null : new UserSummaryVm(d.Id, d.FirstName, d.LastName, d.Email, d.PhoneNumber, d.Role, d.IsActive, d.PhoneNumberConfirmed);
        }
        catch (BusinessException ex) when (ex.Error == BusinessError.Forbidden) { return null; }
    }
}
