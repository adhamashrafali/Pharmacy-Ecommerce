using Pharmacy.DAL.Enums;
using System.ComponentModel.DataAnnotations;

namespace Pharmacy.Web.Models;

public sealed class ProductVm
{
    public long Id { get; set; }
    [Required, StringLength(200)] public string NameAr { get; set; } = "";
    [Required, StringLength(200)] public string NameEn { get; set; } = "";
    public string DescriptionAr { get; set; } = "منتج للعناية اليومية. استشر الصيدلي واتبع إرشادات العبوة.";
    public string DescriptionEn { get; set; } = "Care for your everyday wellbeing. Consult your pharmacist and follow the pack instructions.";
    public List<int> CategoryIds { get; set; } = [];
    public int? BrandId { get; set; }
    public string BrandName { get; set; } = "";
    public List<string> CategoryNames { get; set; } = [];
    [Range(typeof(decimal), "0.01", "9999999999999999.99")] public decimal Price { get; set; }
    public bool IsAvailable { get; set; } = true;
    public bool IsActive { get; set; } = true;
    [Range(1, int.MaxValue)] public int? MaxOrderQuantity { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever] public UploadPreviewVm? Image { get; set; }
    public IFormFile? ImageUpload { get; set; }
    public bool RemoveImage { get; set; }
    public string Color { get; set; } = "#087f65";
    public string Pack { get; set; } = "24";
}

public sealed class CategoryVm
{
    public int Id { get; set; }
    [Required, StringLength(200)] public string NameAr { get; set; } = "";
    [Required, StringLength(200)] public string NameEn { get; set; } = "";
    public string Symbol { get; set; } = "âœš";
    public bool IsActive { get; set; } = true;
}
public sealed class BrandVm
{
    public int Id { get; set; }
    [Required, StringLength(200)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
public sealed class ZoneVm
{
    public int Id { get; set; }
    [Required, StringLength(150)] public string NameAr { get; set; } = "";
    [Required, StringLength(150)] public string NameEn { get; set; } = "";
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal Value { get; set; }
    public bool IsActive { get; set; } = true;
}
public sealed class CatalogVm
{
    public List<ProductVm> Products { get; set; } = [];
    public string? Q { get; set; }
    public int? Category { get; set; }
    public int? BrandId { get; set; }
    public string Sort { get; set; } = "featured";
    public bool Available { get; set; }
    public int Page { get; set; } = 1;
    public int Total { get; set; }
    public int Pages => (int)Math.Ceiling(Total / 8m);
}
public record CartLineVm(ProductVm Product, int Quantity)
{
    public string? ReplacementReason { get; init; }
    public decimal Total => Product.Price * Quantity;
}
public sealed class CartVm
{
    public List<CartLineVm> Lines { get; set; } = [];
    public decimal Subtotal => Lines.Sum(x => x.Product.Price * x.Quantity);
    public decimal Total => Subtotal;
}
public sealed class AddressVm : IValidatableObject
{
    public Guid CustomerId { get; set; }
    public long Id { get; set; }
    [Required, StringLength(80)] public string Label { get; set; } = "";
    [Required, StringLength(100)] public string Governorate { get; set; } = "";
    [Required, StringLength(100)] public string City { get; set; } = "";
    [Required, StringLength(200)] public string Street { get; set; } = "";
    [Required, StringLength(30)] public string BuildingNumber { get; set; } = "";
    [StringLength(20)] public string? Floor { get; set; }
    [StringLength(30)] public string? Apartment { get; set; }
    [StringLength(500)] public string? Directions { get; set; }
    [StringLength(100)] public string? District { get; set; }
    [StringLength(200)] public string? Landmark { get; set; }
    public int ZoneId { get; set; } = 1;
    public bool IsDefault { get; set; }
    [Required(ErrorMessage = "Select your delivery location on the map / Ø­Ø¯Ø¯ Ù…ÙˆÙ‚Ø¹ Ø§Ù„ØªÙˆØµÙŠÙ„ Ø¹Ù„Ù‰ Ø§Ù„Ø®Ø±ÙŠØ·Ø©")]
    [Range(typeof(decimal), "-90", "90", ErrorMessage = "Choose a valid location on the map / Ø§Ø®ØªØ± Ù…ÙˆÙ‚Ø¹Ø§Ù‹ ØµØ§Ù„Ø­Ø§Ù‹ Ø¹Ù„Ù‰ Ø§Ù„Ø®Ø±ÙŠØ·Ø©")]
    public decimal? Latitude { get; set; }
    [Required(ErrorMessage = "Select your delivery location on the map / Ø­Ø¯Ø¯ Ù…ÙˆÙ‚Ø¹ Ø§Ù„ØªÙˆØµÙŠÙ„ Ø¹Ù„Ù‰ Ø§Ù„Ø®Ø±ÙŠØ·Ø©")]
    [Range(typeof(decimal), "-180", "180", ErrorMessage = "Choose a valid location on the map / Ø§Ø®ØªØ± Ù…ÙˆÙ‚Ø¹Ø§Ù‹ ØµØ§Ù„Ø­Ø§Ù‹ Ø¹Ù„Ù‰ Ø§Ù„Ø®Ø±ÙŠØ·Ø©")]
    public decimal? Longitude { get; set; }

    public AddressVm Snapshot() => (AddressVm)MemberwiseClone();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Latitude.HasValue != Longitude.HasValue)
            yield return new ValidationResult("Choose a valid location on the map / Ø§Ø®ØªØ± Ù…ÙˆÙ‚Ø¹Ø§Ù‹ ØµØ§Ù„Ø­Ø§Ù‹ Ø¹Ù„Ù‰ Ø§Ù„Ø®Ø±ÙŠØ·Ø©",
                [nameof(Latitude), nameof(Longitude)]);
    }
}
public class CheckoutVm
{
    [Required, StringLength(200)] public string ShippingName { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9]{10,15}$")] public string ShippingPhone { get; set; } = "";
    [Range(1, long.MaxValue)] public long AddressId { get; set; }
    [EnumDataType(typeof(UnavailablePolicy))] public UnavailablePolicy UnavailablePolicy { get; set; } = UnavailablePolicy.Replace;
    [StringLength(50)] public string? Coupon { get; set; }
    public string Key { get; set; } = "";
    public CartVm Cart { get; set; } = new();
    public List<AddressVm> Addresses { get; set; } = [];
}
public sealed class OrderVm
{
    public Guid CustomerId { get; set; }
    public Guid? DriverId { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public long Id { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.PendingReview;
    public OrderType OrderType { get; set; } = OrderType.Normal;
    public string ShippingName { get; set; } = "";
    public string ShippingPhone { get; set; } = "";
    public AddressVm Address { get; set; } = new();
    [EnumDataType(typeof(UnavailablePolicy))] public UnavailablePolicy UnavailablePolicy { get; set; } = UnavailablePolicy.Replace;
    public List<CartLineVm> Lines { get; set; } = [];
    public decimal DeliveryFee { get; set; }
    public decimal CouponDiscount { get; set; }
    public bool PricingPending { get; set; }
    public decimal? Total => PricingPending ? null : Lines.Sum(x => x.Total) - CouponDiscount + DeliveryFee;
    public string? CouponCodeSnapshot { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string ShippingZoneAr { get; set; } = "";
    public string ShippingZoneEn { get; set; } = "";
    public bool DriverAssigned => DriverId.HasValue;
    public List<UploadPreviewVm> PrescriptionImages { get; set; } = [];
}
public sealed class RequestVm
{
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public long Id { get; set; }
    public long? OrderId { get; set; }
    [StringLength(1000)] public string Description { get; set; } = "";
    public ProductRequestStatus Status { get; set; } = ProductRequestStatus.Pending;
    public List<UploadPreviewVm> Images { get; set; } = [];
    [StringLength(1000)] public string? ReviewNotes { get; set; }
}
// State is a string in the current DAL; do not invent a DAL enum.
public sealed class CouponUsageVm
{
    public long OrderId { get; set; }
    public long CouponId { get; set; }
    public decimal AppliedAmount { get; set; }
    public DateTime ReservedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string State { get; set; } = CouponUsageStates.Reserved;
}
public static class CouponUsageStates
{
    public const string Reserved = "Reserved", Used = "Used", Released = "Released";
}
public sealed class CouponVm
{
    public long Id { get; set; }
    [StringLength(500)] public string? Description { get; set; }
    [Required, StringLength(50)] public string Code { get; set; } = "";
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal Value { get; set; }
    [EnumDataType(typeof(DiscountType))] public DiscountType DiscountType { get; set; } = DiscountType.Fixed;
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal MinimumSubtotal { get; set; }
    [Range(typeof(decimal), "0", "9999999999999999.99")] public decimal? MaximumDiscount { get; set; }
    [Range(1,int.MaxValue)] public int? GlobalLimit { get; set; }
    [Range(1,int.MaxValue)] public int? LimitPerCustomer { get; set; }
    public decimal CalculateDiscount(decimal subtotal) => Math.Min(subtotal, Math.Min(MaximumDiscount ?? decimal.MaxValue, DiscountType == DiscountType.Percent ? decimal.Round(subtotal * Value / 100m, 2, MidpointRounding.AwayFromZero) : Value));
    public bool IsActive { get; set; } = true;
}
public record ManagementVm(string Section);
public record DashboardVm(string Role, List<OrderVm> Orders, List<ProductVm> Products, List<RequestVm> Requests)
{
    public IReadOnlyList<UserSummaryVm> Drivers { get; init; } = [];
}
public sealed class DemoState
{
    public List<CouponUsageVm> CouponUsages { get; set; } = [];
    public List<ProductVm> Products { get; set; } = [];
    public Dictionary<long, int> Cart { get; set; } = [];
    public List<long> Wishlist { get; set; } = [];
    public List<AddressVm> Addresses { get; set; } = [];
    public List<OrderVm> Orders { get; set; } = [];
    public List<RequestVm> Requests { get; set; } = [];
    public List<CategoryVm> Categories { get; set; } = [];
    public List<BrandVm> Brands { get; set; } = [];
    public List<ZoneVm> Zones { get; set; } = [];
    public List<CouponVm> Coupons { get; set; } = [];
}

