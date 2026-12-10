using Pharmacy.DAL.Enums;
namespace Pharmacy.BLL.DTOs;

public sealed record DashboardDto(IReadOnlyList<OrderDto> Orders, IReadOnlyList<ProductDto> Products,
    IReadOnlyList<ProductRequestDto> Requests, IReadOnlyList<UserDto> Drivers, int OrderCount, int PendingCount, int DeliveredCount, decimal CompletedSales)
{
    public int ProductCount { get; init; }
    public IReadOnlyDictionary<int, int> ProductsByCategory { get; init; } = new Dictionary<int, int>();
}
public sealed record AccountOverviewDto(int Orders, int Addresses, int Requests);
public sealed record ReportFilterDto(DateTime? FromUtc = null, DateTime? ToUtc = null, OrderType? OrderType = null, Guid? DriverId = null);
public sealed record SalesReportDto(int DeliveredOrders, decimal CompletedSales, IReadOnlyList<SalesPeriodDto> Periods);
public sealed record SalesPeriodDto(DateTime DateUtc, int DeliveredOrders, decimal Total);
public sealed record DeliveryReportDto(int OutForDelivery, int Delivered, int Returned, int Cancelled);
