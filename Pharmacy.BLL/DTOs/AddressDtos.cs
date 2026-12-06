namespace Pharmacy.BLL.DTOs;

public sealed record AddressInputDto(string Label, int ZoneId, string Governorate, string City, string? District,
    string Street, string BuildingNumber, string? Floor, string? Apartment, string? Landmark, string? Directions,
    decimal? Latitude, decimal? Longitude, bool IsDefault);
public sealed record AddressDto(long Id, Guid CustomerId, string Label, int ZoneId, string Governorate, string City, string? District,
    string Street, string BuildingNumber, string? Floor, string? Apartment, string? Landmark, string? Directions,
    decimal Latitude, decimal Longitude, bool IsDefault);
public sealed record ShippingAddressDto(int ZoneId, string ZoneAr, string ZoneEn, string Name, string Phone,
    string Governorate, string City, string? District, string Street, string BuildingNumber, string? Floor,
    string? Apartment, string? Landmark, string? Directions, decimal Latitude, decimal Longitude);
