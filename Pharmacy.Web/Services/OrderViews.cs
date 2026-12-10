using Microsoft.AspNetCore.Mvc;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.Web.Models;

namespace Pharmacy.Web.Services;

internal static class OrderViews
{
    public static ProductVm Product(ProductDto p) => new()
    {
        Id = p.Id, NameAr = p.NameAr, NameEn = p.NameEn, Price = p.Price, BrandId = p.BrandId,
        CategoryIds = p.CategoryIds.ToList(), IsActive = p.IsActive, IsAvailable = p.IsAvailable,
        MaxOrderQuantity = p.MaxOrderQuantity, Image = p.Image is null ? null : Image(p.Image),
        DescriptionAr = p.DescriptionAr ?? "", DescriptionEn = p.DescriptionEn ?? ""
    };

    public static OrderVm Order(OrderDto o) => new()
    {
        Id = o.Id, CustomerId = o.CustomerId, DriverId = o.DriverId, DriverName = o.DriverName, ReviewedBy = o.ReviewedBy, ReviewedAt = o.ReviewedAt,
        Status = o.Status, OrderType = o.OrderType, UnavailablePolicy = o.UnavailablePolicy,
        ShippingName = o.Shipping.Name, ShippingPhone = o.Shipping.Phone,
        ShippingZoneAr = o.Shipping.ZoneAr, ShippingZoneEn = o.Shipping.ZoneEn,
        Address = new AddressVm
        {
            ZoneId = o.Shipping.ZoneId, Governorate = o.Shipping.Governorate, City = o.Shipping.City,
            District = o.Shipping.District, Street = o.Shipping.Street, BuildingNumber = o.Shipping.BuildingNumber,
            Floor = o.Shipping.Floor, Apartment = o.Shipping.Apartment, Landmark = o.Shipping.Landmark,
            Directions = o.Shipping.Directions, Latitude = o.Shipping.Latitude, Longitude = o.Shipping.Longitude
        },
        Lines = o.Items.Select(i => new CartLineVm(
            new ProductVm { Id = i.ProductId, NameAr = i.NameAr, NameEn = i.NameEn, Price = i.UnitPrice }, i.Quantity)
            { ReplacementReason = i.ReplacementReason }).ToList(),
        DeliveryFee = o.DeliveryFee ?? 0, CouponDiscount = o.CouponDiscount ?? 0, PricingPending = o.Total is null,
        CouponCodeSnapshot = o.CouponCodeSnapshot, CancellationReason = o.CancellationReason,
        ConfirmedAt = o.ConfirmedAt, CreatedAt = o.CreatedAt, UpdatedAt = o.UpdatedAt,
        PrescriptionImages = o.PrescriptionImages.Select(Image).ToList(),
        LinkedRequests = o.Requests.Select(Request).ToList()
    };

    public static RequestVm Request(ProductRequestDto r) => new()
    {
        Id = r.Id, OrderId = r.OrderId, Status = r.Status, Description = r.Description,
        ReviewedBy = r.ReviewedBy, ReviewedAt = r.ReviewedAt, ReviewNotes = r.ReviewNotes,
        Images = r.Images.Select(Image).ToList()
    };

    public static AddressVm Address(AddressDto a) => new()
    {
        Id = a.Id, CustomerId = a.CustomerId, Label = a.Label, ZoneId = a.ZoneId,
        Governorate = a.Governorate, City = a.City, District = a.District, Street = a.Street,
        BuildingNumber = a.BuildingNumber, Floor = a.Floor, Apartment = a.Apartment, Landmark = a.Landmark,
        Directions = a.Directions, Latitude = a.Latitude, Longitude = a.Longitude, IsDefault = a.IsDefault
    };

    public static ZoneVm Zone(DeliveryZoneDto z) =>
        new() { Id = z.Id, NameAr = z.NameAr, NameEn = z.NameEn, Value = z.Fee, IsActive = z.IsActive };

    public static IActionResult Error(Controller controller, BusinessException ex) => ex.Error switch
    {
        BusinessError.NotFound => controller.NotFound(),
        BusinessError.Forbidden => controller.Forbid(),
        _ => controller.BadRequest(ex.Message)
    };

    private static UploadPreviewVm Image(ImageDto image) => new() { Id = image.Id, Name = image.DisplayName };
}
