using System.Globalization;

namespace Pharmacy.Web.Models;

public sealed class DeliveryMapVm
{
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public bool Editable { get; init; }
    public bool ShowDirections { get; init; }
    public string? AddressSelectorId { get; init; }
    public bool HasLocation => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
    public string? DirectionsUrl => HasLocation
        ? "https://www.google.com/maps/dir/?api=1&destination=" +
            Uri.EscapeDataString(string.Create(CultureInfo.InvariantCulture, $"{Latitude},{Longitude}"))
        : null;
}
