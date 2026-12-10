using System;
using System.Threading;
using System.Threading.Tasks;
using Pharmacy.BLL.DTOs;

namespace Pharmacy.BLL.Interfaces;

public interface IPricingService
{
    Task<Quote> QuoteCartAsync(Guid customerId, int zoneId, string? couponCode, CancellationToken ct = default);
    Task<Quote> QuoteAsync(QuoteRequest req, CancellationToken ct = default);
}