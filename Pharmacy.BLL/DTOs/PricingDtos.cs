using System;
using System.Collections.Generic;

namespace Pharmacy.BLL.DTOs;

public enum DiscountKind { Percent, Fixed }

public static class DiscountTypes
{
    public static DiscountKind Parse(string? value) =>
        string.Equals(value, "Percent", StringComparison.OrdinalIgnoreCase)
            ? DiscountKind.Percent
            : DiscountKind.Fixed;
}

public record DiscountRule(DiscountKind Kind, decimal Value);

public record PricingLineInput(long ProductId, int Quantity, decimal UnitPrice, DiscountRule? Direct);

public record QuoteRequest(IReadOnlyList<(long ProductId, int Quantity)> Lines, int ZoneId, string? CouponCode = null);

public record CouponRule(long CouponId, string Code, DiscountKind Kind, decimal Value,
                         decimal MinimumSubtotal, decimal? MaximumDiscount);

public record QuoteLine(long ProductId, int Quantity, decimal UnitPrice, decimal Gross,
                        decimal DirectDiscount, decimal CouponDiscount, decimal LineTotal);

public record Quote(
    IReadOnlyList<QuoteLine> Lines,
    decimal GrossTotal,
    decimal DirectDiscountTotal,
    decimal CouponDiscountTotal,
    decimal DeliveryFee,
    decimal Total,
    long? AppliedCouponId,
    string? AppliedCouponCode,
    string? CouponMessage = null);

public class PricingException : Exception
{
    public PricingException(string message) : base(message) { }
}