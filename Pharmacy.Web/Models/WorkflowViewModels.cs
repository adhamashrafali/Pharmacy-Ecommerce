using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Pharmacy.DAL.Enums;

namespace Pharmacy.Web.Models;

public sealed class OrderSubmissionVm : CheckoutVm
{
    [ValidateNever] public OrderType OrderType { get; set; }
    [StringLength(1000)] public string? Description { get; set; }
    public List<IFormFile> Images { get; set; } = [];
}
// In-memory development previews only; real storage uses the DAL ObjectKey relationships.
public sealed class UploadPreviewVm
{
    public long Id { get; set; }
    public string ObjectKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Bytes { get; set; } = [];
}
public sealed class ReviewLineVm
{
    public long? OriginalProductId { get; set; }
    public long ProductId { get; set; }
    [Range(0,int.MaxValue)] public int Quantity { get; set; }
    [StringLength(1000)] public string? ReplacementReason { get; set; }
}
public sealed class OrderReviewVm
{
    public long Id { get; set; }
    public List<ReviewLineVm> Lines { get; set; } = [];
    public int ZoneId { get; set; }
    [StringLength(1000)] public string? RequestReviewNotes { get; set; }
    // Staff attestation for this command only, never a persisted order flag.
    public bool CustomerConsentConfirmed { get; set; }
    public bool RemoveCoupon { get; set; }
    [ValidateNever] public OrderVm Order { get; set; } = new();
    [ValidateNever] public List<ProductVm> Catalog { get; set; } = [];
    [ValidateNever] public List<ZoneVm> Zones { get; set; } = [];
    [ValidateNever] public ReviewCalculationVm? Calculation { get; set; }
}
public sealed class ReviewCalculationVm
{
    public List<CartLineVm> Lines { get; set; } = [];
    public decimal Subtotal => Lines.Sum(x=>x.Total);
    public decimal DeliveryFee { get; set; }
    public decimal CouponDiscount { get; set; }
    public decimal Total => Subtotal-CouponDiscount+DeliveryFee;
    public bool CancelRequired { get; set; }
    public List<string> Errors { get; set; } = [];
}
public sealed class CancelOrderVm
{
    public long Id { get; set; }
    [Required, StringLength(1000)] public string Reason { get; set; } = "";
}
public sealed record OrderEditorLineVm(int Index, ReviewLineVm Line, List<ProductVm> Catalog);
