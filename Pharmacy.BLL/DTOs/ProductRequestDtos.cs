using Pharmacy.DAL.Enums;
namespace Pharmacy.BLL.DTOs;

/// <summary>Staff view of a product request: the request plus the owner's contact details. Never carries image bytes or storage keys.</summary>
public sealed record StaffProductRequestDto(ProductRequestDto Request, Guid? CustomerId, string? CustomerName,
    string? CustomerPhone, string? CustomerEmail, OrderStatus? OrderStatus, ShippingAddressDto? Shipping = null);
