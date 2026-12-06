using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IDashboardService
{
    Task<DashboardDto> GetAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task<AccountOverviewDto> AccountAsync(ActorDto actor, CancellationToken cancellationToken = default);
}
