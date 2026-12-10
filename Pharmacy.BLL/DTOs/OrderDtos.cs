using Pharmacy.DAL.Enums;
namespace Pharmacy.BLL.DTOs;

public sealed record SubmitOrderDto(Guid CheckoutKey, OrderType OrderType, long AddressId, string ShippingName,
    string ShippingPhone, UnavailablePolicy UnavailablePolicy, string? CouponCode, string? Description, IReadOnlyList<UploadDto> Images);
public sealed record SubmitManualRequestDto(string? Description, IReadOnlyList<UploadDto> Images);

public sealed record OrderItemDto(long Id, long ProductId, string NameAr, string NameEn, int Quantity,
    decimal UnitPrice, decimal? LineTotal, string? ReplacementReason);
public sealed record ProductRequestDto(long Id, long? OrderId, string Description, ProductRequestStatus Status,
    Guid? ReviewedBy, DateTime? ReviewedAt, string? ReviewNotes, DateTime CreatedAt, IReadOnlyList<ImageDto> Images);
public sealed record OrderDto(long Id, Guid CustomerId, Guid? DriverId, string? DriverName, OrderType OrderType,
    OrderStatus Status, UnavailablePolicy UnavailablePolicy, ShippingAddressDto Shipping, IReadOnlyList<OrderItemDto> Items,
    decimal? Subtotal, decimal? CouponDiscount, decimal? DeliveryFee, decimal? Total, long? CouponId, string? CouponCodeSnapshot,
    string? CancellationReason, Guid? ReviewedBy, DateTime? ReviewedAt, DateTime? ConfirmedAt, DateTime CreatedAt, DateTime UpdatedAt,
    IReadOnlyList<ImageDto> PrescriptionImages, IReadOnlyList<ProductRequestDto> Requests);
public sealed record OrderFilterDto(OrderStatus? Status = null, OrderType? Type = null, Guid? CustomerId = null,
    Guid? DriverId = null, int Page = 1, int PageSize = 20, string? Search = null);
public sealed record ReviewItemInputDto(long? OriginalProductId, long ProductId, int Quantity, string? ReplacementReason);
public sealed record ReviewOrderDto(int ZoneId, bool RemoveCoupon, bool CustomerConsentConfirmed, string? RequestReviewNotes, IReadOnlyList<ReviewItemInputDto> Lines);
public sealed record ReviewLineDto(ProductDto Product, int Quantity, decimal LineTotal, string? ReplacementReason);
public sealed record ReviewQuoteDto(IReadOnlyList<ReviewLineDto> Lines, decimal Subtotal, decimal CouponDiscount,
    decimal DeliveryFee, decimal Total, bool CancelRequired, IReadOnlyList<string> Errors);
public sealed record OrderEditorDto(OrderDto Order, IReadOnlyList<ProductDto> Catalog, IReadOnlyList<DeliveryZoneDto> Zones, ReferenceDataDto? ReferenceData = null);
public sealed record CompleteDeliveryDto(OrderStatus Outcome, bool Confirmed);
