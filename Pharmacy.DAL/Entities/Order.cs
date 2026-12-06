using Pharmacy.DAL.Enums;
using System;
using System.Collections.Generic;

namespace Pharmacy.DAL.Entities;

public partial class Order
{
    public long Id { get; set; }

    public Guid CustomerId { get; set; }

    public Guid CheckoutKey { get; set; }

    public Guid? DriverId { get; set; }

    public OrderType OrderType { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.PendingReview;

    public UnavailablePolicy UnavailablePolicy { get; set; }

    public int ZoneId { get; set; }

    public string ShippingZoneAr { get; set; } = null!;

    public string ShippingZoneEn { get; set; } = null!;

    public string ShippingName { get; set; } = null!;

    public string ShippingPhone { get; set; } = null!;

    public string ShippingGovernorate { get; set; } = null!;

    public string ShippingCity { get; set; } = null!;

    public string? ShippingDistrict { get; set; }

    public string ShippingStreet { get; set; } = null!;

    public string ShippingBuildingNumber { get; set; } = null!;

    public string? ShippingFloor { get; set; }

    public string? ShippingApartment { get; set; }

    public string? ShippingLandmark { get; set; }

    public string? ShippingDirections { get; set; }

    public decimal Latitude { get; set; }

    public decimal Longitude { get; set; }

    public long? CouponId { get; set; }

    public string? CouponCodeSnapshot { get; set; }

    public decimal? Subtotal { get; set; }


    public decimal? CouponDiscount { get; set; }

    public decimal? DeliveryFee { get; set; }

    public decimal? Total { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public string? CancellationReason { get; set; }

    public virtual Coupon? Coupon { get; set; }

    public virtual CouponUsage? CouponUsage { get; set; }

    public virtual ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();

    public virtual ICollection<PrescriptionImage> PrescriptionImages { get; set; } = new List<PrescriptionImage>();

    public virtual ICollection<ProductRequest> ProductRequests { get; set; } = new List<ProductRequest>();

    public virtual DeliveryZone Zone { get; set; } = null!;

    public virtual ApplicationUser Customer { get; set; } = null!;

    public virtual ApplicationUser? Driver { get; set; }

    public Guid? ReviewedBy { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public virtual ApplicationUser? Reviewer { get; set; }
}
