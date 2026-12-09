using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class CouponService : ICouponService
{
    private const string ReservedState = "Reserved";
    private const string UsedState = "Used";
    private const string ReleasedState = "Released";

    private readonly PharmacyDbContext _db;

    public CouponService(PharmacyDbContext db) => _db = db;

    // ---------- Admin: list, create, update, usages ----------

    public async Task<PageDto<CouponDto>> SearchAsync(ActorDto actor, CouponFilterDto filter, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);

        var page = filter.Page < 1 ? 1 : filter.Page;
        var size = filter.PageSize is < 1 or > 100 ? 20 : filter.PageSize;

        var query = _db.Coupons.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(c => c.Code.Contains(term)
                                     || (c.Description != null && c.Description.Contains(term)));
        }

        if (filter.IsActive is bool active)
            query = query.Where(c => c.IsActive == active);

        var total = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(c => c.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return new PageDto<CouponDto>(rows.Select(ToDto).ToList(), total, page, size);
    }

    public async Task<CouponDto> CreateAsync(ActorDto actor, CouponInputDto input, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);
        Validate(input);

        var code = input.Code.Trim();
        var normalized = code.ToUpperInvariant();

        var exists = await _db.Coupons.AnyAsync(
            c => c.Code.ToUpper() == normalized || c.NormalizedCode == normalized, cancellationToken);
        if (exists)
            throw new BusinessException(BusinessError.Validation,
                "This coupon code already exists.", "كود الكوبون مستخدم بالفعل.", nameof(input.Code));

        var coupon = new Coupon
        {
            Code = code,
            Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            DiscountType = input.DiscountType,
            DiscountValue = input.DiscountValue,
            StartsAt = input.StartsAt,
            EndsAt = input.EndsAt,
            MinimumSubtotal = input.MinimumSubtotal,
            MaximumDiscount = input.MaximumDiscount,
            GlobalLimit = input.GlobalLimit,
            LimitPerCustomer = input.LimitPerCustomer,
            IsActive = input.IsActive
        };

        _db.Coupons.Add(coupon);
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(coupon);
    }

    public async Task<CouponDto> UpdateAsync(ActorDto actor, long id, CouponInputDto input, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);
        Validate(input);

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
                     ?? throw new BusinessException(BusinessError.NotFound,
                         "Coupon not found.", "الكوبون غير موجود.");

        var code = input.Code.Trim();
        var normalized = code.ToUpperInvariant();

        var exists = await _db.Coupons.AnyAsync(
            c => c.Id != id && (c.Code.ToUpper() == normalized || c.NormalizedCode == normalized), cancellationToken);
        if (exists)
            throw new BusinessException(BusinessError.Validation,
                "This coupon code already exists.", "كود الكوبون مستخدم بالفعل.", nameof(input.Code));

        coupon.Code = code;
        coupon.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        coupon.DiscountType = input.DiscountType;
        coupon.DiscountValue = input.DiscountValue;
        coupon.StartsAt = input.StartsAt;
        coupon.EndsAt = input.EndsAt;
        coupon.MinimumSubtotal = input.MinimumSubtotal;
        coupon.MaximumDiscount = input.MaximumDiscount;
        coupon.GlobalLimit = input.GlobalLimit;
        coupon.LimitPerCustomer = input.LimitPerCustomer;
        coupon.IsActive = input.IsActive;

        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(coupon);
    }

    public async Task<IReadOnlyList<CouponUsageDto>> UsagesAsync(ActorDto actor, long? couponId = null, CancellationToken cancellationToken = default)
    {
        RequireAdmin(actor);

        var query = _db.CouponUsages.AsNoTracking();

        if (couponId is long id)
        {
            if (id <= 0)
                throw new BusinessException(BusinessError.Validation,
                    "Invalid coupon id.", "رقم الكوبون غير صحيح.", nameof(couponId));
            query = query.Where(u => u.CouponId == id);
        }

        var rows = await query
            .OrderByDescending(u => u.ReservedAt)
            .Take(500)
            .ToListAsync(cancellationToken);

        return rows.Select(u => new CouponUsageDto(
            u.OrderId, u.CouponId, u.State, u.AppliedAmount, u.ReservedAt, u.UpdatedAt)).ToList();
    }

    // ---------- Checkout: quote, reserve, redeem, release ----------

    public async Task<CouponQuoteDto> QuoteAsync(ActorDto actor, string code, decimal subtotal, long? orderId = null, CancellationToken cancellationToken = default)
    {
        RequireCustomerOrStaff(actor);
        var (coupon, discount) = await EvaluateAsync(actor.UserId, code, subtotal, orderId, cancellationToken);
        return new CouponQuoteDto(coupon.Id, coupon.Code, discount);
    }

    public async Task<CouponQuoteDto> ReserveCouponAsync(ActorDto actor, string code, decimal subtotal, long orderId, CancellationToken cancellationToken = default)
    {
        if (orderId <= 0)
            throw new BusinessException(BusinessError.Validation, "Invalid order.", "الأوردر غير صحيح.");

        IDbContextTransaction? owned = null;
        try
        {
            // Serializable keeps two buyers from claiming the last coupon use.
            if (_db.Database.CurrentTransaction is null)
                owned = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            var (coupon, discount) = await EvaluateAsync(actor.UserId, code, subtotal, orderId, cancellationToken);
            var now = DateTime.UtcNow;

            var usage = await _db.CouponUsages.FirstOrDefaultAsync(u => u.OrderId == orderId, cancellationToken);

            if (usage is not null && usage.CouponId != coupon.Id)
            {
                _db.CouponUsages.Remove(usage);
                usage = null;
            }

            if (usage is null)
            {
                _db.CouponUsages.Add(new CouponUsage
                {
                    OrderId = orderId,
                    CouponId = coupon.Id,
                    State = ReservedState,
                    AppliedAmount = discount,
                    ReservedAt = now,
                    UpdatedAt = now
                });
            }
            else
            {
                usage.State = ReservedState;
                usage.AppliedAmount = discount;
                usage.ReservedAt = now;
                usage.UpdatedAt = now;
            }

            await _db.SaveChangesAsync(cancellationToken);

            if (owned is not null)
                await owned.CommitAsync(cancellationToken);

            return new CouponQuoteDto(coupon.Id, coupon.Code, discount);
        }
        finally
        {
            if (owned is not null)
                await owned.DisposeAsync();
        }
    }

    public async Task RedeemCouponAsync(long orderId, CancellationToken cancellationToken = default)
        => await ChangeUsageStateAsync(orderId, UsedState, cancellationToken);

    public async Task ReleaseCouponAsync(long orderId, CancellationToken cancellationToken = default)
        => await ChangeUsageStateAsync(orderId, ReleasedState, cancellationToken);

    private async Task ChangeUsageStateAsync(long orderId, string state, CancellationToken cancellationToken)
    {
        var usage = await _db.CouponUsages.FirstOrDefaultAsync(u => u.OrderId == orderId, cancellationToken);
        if (usage is null || usage.State == state)
            return;

        usage.State = state;
        usage.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    // ---------- Shared logic ----------

    private async Task<(Coupon Coupon, decimal Discount)> EvaluateAsync(
        Guid customerId, string code, decimal subtotal, long? excludeOrderId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new BusinessException(BusinessError.Validation, "Enter a coupon code.", "اكتبي كود الكوبون.", nameof(code));
        if (subtotal < 0)
            throw new BusinessException(BusinessError.Validation, "Invalid order total.", "إجمالي الأوردر غير صحيح.");

        var normalized = code.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;

        var coupon = await _db.Coupons.FirstOrDefaultAsync(
            c => c.NormalizedCode == normalized || c.Code.ToUpper() == normalized, cancellationToken);

        if (coupon is null || !coupon.IsActive)
            throw new BusinessException(BusinessError.Validation,
                "This coupon is not valid.", "الكوبون غير صحيح.", nameof(code));

        if (coupon.StartsAt is DateTime startsAt && startsAt > now)
            throw new BusinessException(BusinessError.RuleViolation,
                "This coupon is not active yet.", "الكوبون لسه مش مفعّل.");

        if (coupon.EndsAt is DateTime endsAt && endsAt < now)
            throw new BusinessException(BusinessError.RuleViolation,
                "This coupon has expired.", "الكوبون منتهي الصلاحية.");

        if (subtotal < coupon.MinimumSubtotal)
            throw new BusinessException(BusinessError.RuleViolation,
                $"Order must be at least {coupon.MinimumSubtotal:0.00} to use this coupon.",
                $"أقل مبلغ لاستخدام الكوبون {coupon.MinimumSubtotal:0.00}.");

        if (coupon.GlobalLimit is int globalLimit)
        {
            var usedCount = await _db.CouponUsages.CountAsync(
                u => u.CouponId == coupon.Id && (u.State == ReservedState || u.State == UsedState), cancellationToken);

            if (usedCount >= globalLimit)
                throw new BusinessException(BusinessError.RuleViolation,
                    "This coupon has reached its usage limit.", "الكوبون وصل للحد الأقصى للاستخدام.");
        }

        if (coupon.LimitPerCustomer is int perCustomer)
        {
            var customerCount = await _db.CouponUsages.CountAsync(
                u => u.CouponId == coupon.Id
                     && (u.State == ReservedState || u.State == UsedState)
                     && u.Order.CustomerId == customerId
                     && (excludeOrderId == null || u.OrderId != excludeOrderId), cancellationToken);

            if (customerCount >= perCustomer)
                throw new BusinessException(BusinessError.RuleViolation,
                    "You have already used this coupon.", "استخدمتي الكوبون ده قبل كده.");
        }

        var discount = IsPercent(coupon.DiscountType)
            ? Math.Round(subtotal * Math.Clamp(coupon.DiscountValue, 0m, 100m) / 100m, 2, MidpointRounding.AwayFromZero)
            : coupon.DiscountValue;

        if (coupon.MaximumDiscount is decimal cap)
            discount = Math.Min(discount, cap);

        discount = Math.Clamp(discount, 0m, subtotal);

        if (discount <= 0)
            throw new BusinessException(BusinessError.RuleViolation,
                "This coupon gives no discount for this order.", "الكوبون ده مش بيدي خصم على الأوردر.");

        return (coupon, discount);
    }

    private static bool IsPercent(DiscountType type)
        => string.Equals(type.ToString(), "Percent", StringComparison.OrdinalIgnoreCase);

    private static void Validate(CouponInputDto input)
    {
        if (string.IsNullOrWhiteSpace(input.Code))
            throw new BusinessException(BusinessError.Validation, "Coupon code is required.", "كود الكوبون مطلوب.", nameof(input.Code));

        if (input.Code.Trim().Length > 50)
            throw new BusinessException(BusinessError.Validation, "Coupon code is too long.", "كود الكوبون أطول من اللازم.", nameof(input.Code));

        if (input.Description is not null && input.Description.Length > 500)
            throw new BusinessException(BusinessError.Validation, "Description is too long.", "الوصف أطول من اللازم.", nameof(input.Description));

        if (input.DiscountValue < 0)
            throw new BusinessException(BusinessError.Validation, "Discount cannot be negative.", "الخصم لا يكون بالسالب.", nameof(input.DiscountValue));

        if (IsPercent(input.DiscountType) && input.DiscountValue > 100)
            throw new BusinessException(BusinessError.Validation, "Percentage cannot exceed 100.", "النسبة لا تزيد عن 100.", nameof(input.DiscountValue));

        if (input.MinimumSubtotal < 0)
            throw new BusinessException(BusinessError.Validation, "Minimum subtotal cannot be negative.", "أقل مبلغ لا يكون بالسالب.", nameof(input.MinimumSubtotal));

        if (input.MaximumDiscount is decimal max && max < 0)
            throw new BusinessException(BusinessError.Validation, "Maximum discount cannot be negative.", "أقصى خصم لا يكون بالسالب.", nameof(input.MaximumDiscount));

        if (input.GlobalLimit is int global && global <= 0)
            throw new BusinessException(BusinessError.Validation, "Global limit must be positive.", "الحد الكلي لازم يكون أكبر من صفر.", nameof(input.GlobalLimit));

        if (input.LimitPerCustomer is int perCustomer && perCustomer <= 0)
            throw new BusinessException(BusinessError.Validation, "Per-customer limit must be positive.", "الحد للعميل لازم يكون أكبر من صفر.", nameof(input.LimitPerCustomer));

        if (input.StartsAt is DateTime startsAt && input.EndsAt is DateTime endsAt && startsAt > endsAt)
            throw new BusinessException(BusinessError.Validation, "Start date must be before the end date.", "تاريخ البداية لازم يكون قبل النهاية.", nameof(input.StartsAt));
    }

    private static CouponDto ToDto(Coupon c) => new(
        c.Id, c.Code, c.Description, c.DiscountType, c.DiscountValue, c.StartsAt, c.EndsAt,
        c.MinimumSubtotal, c.MaximumDiscount, c.GlobalLimit, c.LimitPerCustomer, c.IsActive);

    private static void RequireAdmin(ActorDto actor)
    {
        if (!string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException(BusinessError.Forbidden,
                "Only an administrator can manage coupons.", "الإجراء ده للأدمن بس.");
    }

    private static void RequireCustomerOrStaff(ActorDto actor)
    {
        var allowed = string.Equals(actor.Role, "Customer", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(actor.Role, "Pharmacist", StringComparison.OrdinalIgnoreCase);

        if (!allowed)
            throw new BusinessException(BusinessError.Forbidden,
                "You are not allowed to use coupons.", "مش مسموحلك باستخدام الكوبونات.");
    }
}