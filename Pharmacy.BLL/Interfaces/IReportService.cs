using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IReportService
{
    Task<SalesReportDto> SalesAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default);
    Task<DeliveryReportDto> DeliveryAsync(ActorDto actor, ReportFilterDto filter, CancellationToken cancellationToken = default);
}
