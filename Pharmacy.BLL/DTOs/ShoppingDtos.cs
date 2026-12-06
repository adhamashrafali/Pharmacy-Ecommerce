using Pharmacy.DAL.Enums;
namespace Pharmacy.BLL.DTOs;

public sealed record CartLineDto(ProductDto Product, int Quantity, decimal LineTotal);
public sealed record CartDto(IReadOnlyList<CartLineDto> Lines, decimal Subtotal);
public sealed record WishlistDto(IReadOnlyList<ProductDto> Products);
public sealed record CartItemInputDto(long ProductId, int Quantity);
public sealed record CouponInputDto(string Code, string? Description, DiscountType DiscountType, decimal DiscountValue,
    DateTime? StartsAt, DateTime? EndsAt, decimal MinimumSubtotal, decimal? MaximumDiscount, int? GlobalLimit, int? LimitPerCustomer, bool IsActive);
public sealed record CouponDto(long Id, string Code, string? Description, DiscountType DiscountType, decimal DiscountValue,
    DateTime? StartsAt, DateTime? EndsAt, decimal MinimumSubtotal, decimal? MaximumDiscount, int? GlobalLimit, int? LimitPerCustomer, bool IsActive);
public sealed record CouponUsageDto(long OrderId, long CouponId, string State, decimal AppliedAmount, DateTime ReservedAt, DateTime UpdatedAt);
public sealed record CouponQuoteDto(long CouponId, string Code, decimal Discount);
public sealed record CouponFilterDto(string? Search = null, bool? IsActive = null, int Page = 1, int PageSize = 20);
