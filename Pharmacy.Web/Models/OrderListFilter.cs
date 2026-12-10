using Pharmacy.DAL.Enums;

namespace Pharmacy.Web.Models;

public sealed record OrderListFilter(OrderStatus? Status, string? Search, int Page, int PageSize, int Total);
