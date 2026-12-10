using Pharmacy.BLL.DTOs;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Internal;

/// <summary>Entity-to-DTO projections for the identity and product-request services. Storage keys are never mapped.</summary>
internal static class IdentityMappings
{
    public static ImageDto ToImageDto(long id, string objectKey) =>
        new(id, objectKey.EndsWith(".png", StringComparison.Ordinal) ? "image.png" : "image.jpg");

    public static ProductRequestDto ToRequestDto(ProductRequest r) =>
        new(r.Id, r.OrderId, r.Description, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes, r.CreatedAt,
            r.ProductRequestImages.OrderBy(i => i.Id).Select(i => ToImageDto(i.Id, i.ObjectKey)).ToList());

    public static AddressDto ToAddressDto(Address a) =>
        new(a.Id, a.CustomerId, a.Label, a.ZoneId, a.Governorate, a.City, a.District, a.Street, a.BuildingNumber,
            a.Floor, a.Apartment, a.Landmark, a.Directions, a.Latitude, a.Longitude, a.IsDefault);

    public static ShippingAddressDto ToShippingDto(Order o) =>
        new(o.ZoneId, o.ShippingZoneAr, o.ShippingZoneEn, o.ShippingName, o.ShippingPhone,
            o.ShippingGovernorate, o.ShippingCity, o.ShippingDistrict, o.ShippingStreet, o.ShippingBuildingNumber,
            o.ShippingFloor, o.ShippingApartment, o.ShippingLandmark, o.ShippingDirections, o.Latitude, o.Longitude);

    public static OrderDto ToOrderDto(Order o) =>
        new(o.Id, o.CustomerId, o.DriverId, o.Driver is null ? null : $"{o.Driver.FirstName} {o.Driver.LastName}".Trim(),
            o.OrderType, o.Status, o.UnavailablePolicy,
            ToShippingDto(o),
            o.OrderItems.OrderBy(i => i.Id)
                .Select(i => new OrderItemDto(i.Id, i.ProductId, i.NameAr, i.NameEn, i.Quantity, i.UnitPrice, i.LineTotal, i.ReplacementReason))
                .ToList(),
            o.Subtotal, o.CouponDiscount, o.DeliveryFee, o.Total, o.CouponId, o.CouponCodeSnapshot,
            o.CancellationReason, o.ReviewedBy, o.ReviewedAt, o.ConfirmedAt, o.CreatedAt, o.UpdatedAt,
            o.PrescriptionImages.OrderBy(i => i.Id).Select(i => ToImageDto(i.Id, i.ObjectKey)).ToList(),
            o.ProductRequests.OrderBy(r => r.Id).Select(ToRequestDto).ToList());
}
