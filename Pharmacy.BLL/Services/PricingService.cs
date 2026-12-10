// Pharmacy.BLL/Services/PricingService.cs
// One pricing service, used by checkout AND by Developer 1's pharmacist review.
// Order of operations from the plan: direct discounts -> coupon -> delivery fee.
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;

namespace Pharmacy.BLL.Services;

public class PricingService : IPricingService
{
    private readonly PharmacyDbContext _db;
    public PricingService(PharmacyDbContext db) => _db = db;

    public async Task<Quote> QuoteCartAsync(Guid customerId, int zoneId, string? couponCode, CancellationToken ct = default)
    {
        var items = await _db.CartItems.AsNoTracking()
            .Where(i => i.CustomerId == customerId)
            .Select(i => new { i.ProductId, i.Quantity })
            .ToListAsync(ct);
        var lines = items.Select(i => (i.ProductId, i.Quantity)).ToList();
        return await QuoteAsync(new QuoteRequest(lines, zoneId, couponCode), ct);
    }

    public async Task<Quote> QuoteAsync(QuoteRequest req, CancellationToken ct = default)
    {
        if (req.Lines.Count == 0) throw new PricingException("Cart is empty.");
        var ids = req.Lines.Select(l => l.ProductId).Distinct().ToList();
        if (ids.Count != req.Lines.Count) throw new PricingException("A product appears twice.");

        var now = DateTime.UtcNow;

        var products = await _db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Price, p.IsActive, p.IsAvailable })
            .ToDictionaryAsync(p => p.Id, ct);

        decimal? fee = await _db.DeliveryZones.AsNoTracking()
            .Where(z => z.Id == req.ZoneId && z.IsActive)
            .Select(z => (decimal?)z.Fee)
            .FirstOrDefaultAsync(ct);
        if (fee is null) throw new PricingException("Delivery zone is not available.");

        // NOTE: the ProductDiscounts table is no longer part of the model (Developer 1's latest schema),
        // so there are no direct product discounts for now. The calculator still supports them:
        // when the table comes back, load the discounts here and pass a DiscountRule per line.
        var inputs = new List<PricingLineInput>();
        foreach (var (productId, qty) in req.Lines)
        {
            if (qty <= 0) throw new PricingException("Invalid quantity.");
            if (!products.TryGetValue(productId, out var p) || !p.IsActive || !p.IsAvailable)
                throw new PricingException($"Product {productId} is not available.");
            inputs.Add(new PricingLineInput(productId, qty, p.Price, null));
        }

        CouponRule? rule = null;
        if (!string.IsNullOrWhiteSpace(req.CouponCode))
        {
            var normalized = req.CouponCode.Trim().ToUpperInvariant();
            var c = await _db.Coupons.AsNoTracking().FirstOrDefaultAsync(x =>
                x.NormalizedCode == normalized && x.IsActive
                && (x.StartsAt == null || x.StartsAt <= now)
                && (x.EndsAt == null || x.EndsAt >= now), ct);
            if (c is not null)
                rule = new CouponRule(c.Id, c.Code, DiscountTypes.Parse(c.DiscountType.ToString()), c.DiscountValue,
                                      c.MinimumSubtotal, c.MaximumDiscount);
            // Usage limits are NOT checked here: a quote reserves nothing.
            // ReserveCouponAsync enforces them atomically at checkout.
        }

        var quote = PricingCalculator.Calculate(inputs, rule, fee.Value);
        if (rule is null && !string.IsNullOrWhiteSpace(req.CouponCode))
            quote = quote with { CouponMessage = "Coupon is invalid or expired." };
        return quote;
    }
}

/// Pure logic: no database, easy to unit test.
public static class PricingCalculator
{
    // Money is handled in cents (long) so allocations always add up exactly.
    private static long ToCents(decimal v) => (long)Math.Round(v * 100m, MidpointRounding.AwayFromZero);
    private static decimal FromCents(long c) => c / 100m;

    public static Quote Calculate(IReadOnlyList<PricingLineInput> lines, CouponRule? coupon, decimal deliveryFee)
    {
        if (lines.Count == 0) throw new PricingException("Cart is empty.");
        if (deliveryFee < 0) throw new PricingException("Invalid delivery fee.");

        int n = lines.Count;
        var gross = new long[n];
        var direct = new long[n];
        var net = new long[n];

        // 1) Direct (product) discounts, per line, never below zero
        for (int i = 0; i < n; i++)
        {
            var l = lines[i];
            if (l.Quantity <= 0 || l.UnitPrice < 0) throw new PricingException("Invalid line.");
            gross[i] = ToCents(l.UnitPrice) * l.Quantity;
            long d = 0;
            if (l.Direct is not null)
                d = l.Direct.Kind == DiscountKind.Percent
                    ? ToCents(FromCents(gross[i]) * Math.Clamp(l.Direct.Value, 0m, 100m) / 100m)
                    : ToCents(l.Direct.Value) * l.Quantity;
            direct[i] = Math.Clamp(d, 0L, gross[i]);
            net[i] = gross[i] - direct[i];
        }
        long netTotal = net.Sum();

        // 2) Coupon on the post-discount subtotal
        long couponTotal = 0;
        long? appliedId = null;
        string? appliedCode = null, message = null;
        if (coupon is not null)
        {
            if (netTotal < ToCents(coupon.MinimumSubtotal))
                message = $"Order must be at least {coupon.MinimumSubtotal:0.00} to use this coupon.";
            else
            {
                long c = coupon.Kind == DiscountKind.Percent
                    ? ToCents(FromCents(netTotal) * Math.Clamp(coupon.Value, 0m, 100m) / 100m)
                    : ToCents(coupon.Value);
                if (coupon.MaximumDiscount is decimal cap) c = Math.Min(c, ToCents(cap));
                couponTotal = Math.Clamp(c, 0L, netTotal);
                if (couponTotal > 0) { appliedId = coupon.CouponId; appliedCode = coupon.Code; }
                else message = "This coupon gives no discount for this order.";
            }
        }

        // 3) Allocate the coupon across lines proportionally (largest-remainder method)
        var alloc = AllocateProportionally(couponTotal, net);

        // 4) Delivery fee comes last and is never discounted
        long feeC = ToCents(deliveryFee);
        long total = netTotal - couponTotal + feeC;

        var result = new List<QuoteLine>(n);
        for (int i = 0; i < n; i++)
            result.Add(new QuoteLine(lines[i].ProductId, lines[i].Quantity, lines[i].UnitPrice,
                FromCents(gross[i]), FromCents(direct[i]), FromCents(alloc[i]), FromCents(net[i] - alloc[i])));

        // Reconcile line allocations with order-level totals (the DB computes the same sums)
        if (alloc.Sum() != couponTotal || result.Sum(r => ToCents(r.LineTotal)) != netTotal - couponTotal)
            throw new InvalidOperationException("Pricing reconciliation failed.");

        return new Quote(result, FromCents(gross.Sum()), FromCents(direct.Sum()), FromCents(couponTotal),
            FromCents(feeC), FromCents(total), appliedId, appliedCode, message);
    }

    private static long[] AllocateProportionally(long amount, long[] weights)
    {
        var shares = new long[weights.Length];
        long totalWeight = weights.Sum();
        if (amount == 0 || totalWeight == 0) return shares;

        var rem = new long[weights.Length];
        long given = 0;
        for (int i = 0; i < weights.Length; i++)
        {
            shares[i] = amount * weights[i] / totalWeight;
            rem[i] = amount * weights[i] % totalWeight;
            given += shares[i];
        }
        // hand out the leftover cents to the largest remainders
        foreach (var i in Enumerable.Range(0, weights.Length)
                     .OrderByDescending(i => rem[i]).ThenBy(i => i).Take((int)(amount - given)))
            shares[i]++;
        return shares;
    }
}