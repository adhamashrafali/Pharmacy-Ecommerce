namespace Pharmacy.BLL.DTOs;

public record ProductInputDto(string NameAr, string NameEn, string? DescriptionAr, string? DescriptionEn,
    decimal Price, List<int> CategoryIds, int? BrandId, int? MaxOrderQuantity, bool IsActive, bool IsAvailable,
    UploadDto? Image = null, bool RemoveImage = false);
// Same writable contract is used for create/update; id comes from the route, never a second conflicting field.
public sealed record ProductDto(long Id, string NameAr, string NameEn, string? DescriptionAr, string? DescriptionEn,
    decimal Price, IReadOnlyList<int> CategoryIds, int? BrandId, int? MaxOrderQuantity, bool IsActive, bool IsAvailable, ImageDto? Image);
public sealed record ProductFilterDto(string? Search = null, int? CategoryId = null, int? BrandId = null,
    bool AvailableOnly = false, bool IncludeInactive = false, string Sort = "featured", bool Arabic = false, int Page = 1, int PageSize = 8);
public sealed record CategoryInputDto(string NameAr, string NameEn, bool IsActive);
// Existing form edits only these fields; preserve ParentId/descriptions/DisplayOrder when updating.
public sealed record CategoryDto(int Id, string NameAr, string NameEn, bool IsActive, int? ParentId, string? DescriptionAr, string? DescriptionEn, int DisplayOrder);
public sealed record BrandInputDto(string Name, bool IsActive);
public sealed record BrandDto(int Id, string Name, bool IsActive);
public sealed record DeliveryZoneInputDto(string NameAr, string NameEn, decimal Fee, bool IsActive);
public sealed record DeliveryZoneDto(int Id, string NameAr, string NameEn, decimal Fee, bool IsActive);
public sealed record ReferenceDataDto(IReadOnlyList<CategoryDto> Categories, IReadOnlyList<BrandDto> Brands, IReadOnlyList<DeliveryZoneDto> Zones);
