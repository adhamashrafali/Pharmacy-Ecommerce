using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Pharmacy.BLL.Services;

public sealed class ReferenceDataService : IReferenceDataService
{
    private readonly PharmacyDbContext _db;
    private readonly UserManager<ApplicationUser> _users;

    public ReferenceDataService(PharmacyDbContext db, UserManager<ApplicationUser> users)
    {
        _db = db;
        _users = users;
    }

    public async Task<ReferenceDataDto> GetAsync(ActorDto? actor, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        if (includeInactive) await RequireAdminAsync(actor, cancellationToken);
        var categories = _db.Categories.AsNoTracking();
        var brands = _db.Brands.AsNoTracking();
        var zones = _db.DeliveryZones.AsNoTracking();
        if (!includeInactive)
        {
            categories = categories.Where(c => c.IsActive);
            brands = brands.Where(b => b.IsActive);
            zones = zones.Where(z => z.IsActive);
        }

        var categoryDtos = await categories.OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameEn).ThenBy(c => c.Id)
            .Select(c => new CategoryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.ParentId, c.DescriptionAr, c.DescriptionEn, c.DisplayOrder))
            .ToListAsync(cancellationToken);
        var brandDtos = await brands.OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new BrandDto(b.Id, b.Name, b.IsActive)).ToListAsync(cancellationToken);
        var zoneDtos = await zones.OrderBy(z => z.NameEn).ThenBy(z => z.Id)
            .Select(z => new DeliveryZoneDto(z.Id, z.NameAr, z.NameEn, z.Fee, z.IsActive)).ToListAsync(cancellationToken);
        return new ReferenceDataDto(categoryDtos, brandDtos, zoneDtos);
    }

    public async Task<CategoryDto> CreateCategoryAsync(ActorDto actor, CategoryInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        var (nameAr, nameEn) = ValidateCategoryInput(input);
        // ParentId / descriptions / DisplayOrder are not part of the form, so they keep their defaults.
        var category = new Category { NameAr = nameAr, NameEn = nameEn, IsActive = input.IsActive };
        _db.Categories.Add(category);
        await SaveReferenceAsync(cancellationToken);
        return ToCategoryDto(category);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(ActorDto actor, int id, CategoryInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        if (id <= 0) throw InvalidReference("The category ID is invalid.", "Id");
        var (nameAr, nameEn) = ValidateCategoryInput(input);
        var category = await _db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (category is null) throw new BusinessException(BusinessError.NotFound, "The category was not found.", "القسم غير موجود.");
        // Only the fields on the form change; ParentId, descriptions and DisplayOrder are preserved.
        category.NameAr = nameAr;
        category.NameEn = nameEn;
        category.IsActive = input.IsActive;
        await SaveReferenceAsync(cancellationToken);
        return ToCategoryDto(category);
    }

    public async Task<BrandDto> CreateBrandAsync(ActorDto actor, BrandInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        var name = ValidateBrandInput(input);
        await EnsureBrandNameAvailableAsync(name, null, cancellationToken);
        var brand = new Brand { Name = name, IsActive = input.IsActive };
        _db.Brands.Add(brand);
        await SaveReferenceAsync(cancellationToken);
        return new BrandDto(brand.Id, brand.Name, brand.IsActive);
    }

    public async Task<BrandDto> UpdateBrandAsync(ActorDto actor, int id, BrandInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        if (id <= 0) throw InvalidReference("The brand ID is invalid.", "Id");
        var name = ValidateBrandInput(input);
        var brand = await _db.Brands.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (brand is null) throw new BusinessException(BusinessError.NotFound, "The brand was not found.", "العلامة التجارية غير موجودة.");
        await EnsureBrandNameAvailableAsync(name, id, cancellationToken);
        brand.Name = name;
        brand.IsActive = input.IsActive;
        await SaveReferenceAsync(cancellationToken);
        return new BrandDto(brand.Id, brand.Name, brand.IsActive);
    }
    public async Task<DeliveryZoneDto> CreateDeliveryZoneAsync(ActorDto actor, DeliveryZoneInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        ValidateZoneInput(input);
        var nameAr = input.NameAr.Trim();
        var nameEn = input.NameEn.Trim();
        await EnsureZoneNamesAvailableAsync(nameAr, nameEn, null, cancellationToken);
        var zone = new DeliveryZone { NameAr = nameAr, NameEn = nameEn, Fee = input.Fee, IsActive = input.IsActive };
        _db.DeliveryZones.Add(zone);
        await SaveZoneAsync(cancellationToken);
        return ToDeliveryZoneDto(zone);
    }

    public async Task<DeliveryZoneDto> UpdateDeliveryZoneAsync(ActorDto actor, int id, DeliveryZoneInputDto input, CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(actor, cancellationToken);
        if (id <= 0) throw Invalid("The delivery zone ID is invalid.", "Id");
        ValidateZoneInput(input);
        var zone = await _db.DeliveryZones.SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        if (zone is null) throw new BusinessException(BusinessError.NotFound, "The delivery zone was not found.", "منطقة التوصيل غير موجودة.");
        var nameAr = input.NameAr.Trim();
        var nameEn = input.NameEn.Trim();
        await EnsureZoneNamesAvailableAsync(nameAr, nameEn, id, cancellationToken);
        zone.NameAr = nameAr;
        zone.NameEn = nameEn;
        zone.Fee = input.Fee;
        zone.IsActive = input.IsActive;
        await SaveZoneAsync(cancellationToken);
        return ToDeliveryZoneDto(zone);
    }

    private async Task RequireAdminAsync(ActorDto? actor, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || actor.Role != AppRoles.Admin) throw Forbidden();
        var user = await _users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != AppRoles.Admin) throw Forbidden();
    }

    private async Task EnsureZoneNamesAvailableAsync(string nameAr, string nameEn, int? exceptId, CancellationToken cancellationToken)
    {
        var query = _db.DeliveryZones.AsNoTracking().Where(z => !exceptId.HasValue || z.Id != exceptId.Value);
        if (await query.AnyAsync(z => z.NameAr == nameAr || z.NameEn == nameEn, cancellationToken))
            throw new BusinessException(BusinessError.Validation, "A delivery zone with one of these names already exists.", "توجد منطقة توصيل بهذا الاسم بالفعل.", "Name");
    }

    private async Task SaveZoneAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new BusinessException(BusinessError.RuleViolation, "The delivery zone could not be saved because its name is already in use or it is referenced by existing data.",
                "تعذر حفظ منطقة التوصيل لأن اسمها مستخدم أو لارتباطها ببيانات موجودة.");
        }
    }

    private static void ValidateZoneInput(DeliveryZoneInputDto input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.NameAr) || input.NameAr.Trim().Length > 150 ||
            string.IsNullOrWhiteSpace(input.NameEn) || input.NameEn.Trim().Length > 150 ||
            input.Fee < 0 || input.Fee > 9999999999999999.99m || decimal.Round(input.Fee, 2) != input.Fee)
            throw Invalid("Enter valid delivery zone names and a nonnegative fee with at most two decimal places.", "Fee");
    }

    private static DeliveryZoneDto ToDeliveryZoneDto(DeliveryZone zone) =>
        new(zone.Id, zone.NameAr, zone.NameEn, zone.Fee, zone.IsActive);

    private static BusinessException Invalid(string message, string? field = null) =>
        new(BusinessError.Validation, message, "تحقق من بيانات منطقة التوصيل.", field);

    private static BusinessException Forbidden() =>
        new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
    private static (string NameAr, string NameEn) ValidateCategoryInput(CategoryInputDto input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var nameAr = input.NameAr?.Trim() ?? "";
        var nameEn = input.NameEn?.Trim() ?? "";
        if (nameAr.Length is 0 or > 200 || nameEn.Length is 0 or > 200)
            throw InvalidReference("Enter Arabic and English category names of at most 200 characters.", "Name");
        return (nameAr, nameEn);
    }

    private static string ValidateBrandInput(BrandInputDto input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var name = input.Name?.Trim() ?? "";
        if (name.Length is 0 or > 200) throw InvalidReference("Enter a brand name of at most 200 characters.", "Name");
        return name;
    }

    private async Task EnsureBrandNameAvailableAsync(string name, int? exceptId, CancellationToken cancellationToken)
    {
        var query = _db.Brands.AsNoTracking().Where(b => !exceptId.HasValue || b.Id != exceptId.Value);
        if (await query.AnyAsync(b => b.Name == name, cancellationToken))
            throw new BusinessException(BusinessError.Validation, "A brand with this name already exists.", "توجد علامة تجارية بهذا الاسم بالفعل.", "Name");
    }

    private async Task SaveReferenceAsync(CancellationToken cancellationToken)
    {
        try { await _db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            throw new BusinessException(BusinessError.RuleViolation, "The item could not be saved because its name is already in use or it is referenced by existing data.",
                "تعذر الحفظ لأن الاسم مستخدم أو لارتباطه ببيانات موجودة.");
        }
    }

    private static CategoryDto ToCategoryDto(Category c) =>
        new(c.Id, c.NameAr, c.NameEn, c.IsActive, c.ParentId, c.DescriptionAr, c.DescriptionEn, c.DisplayOrder);

    private static BusinessException InvalidReference(string message, string? field = null) =>
        new(BusinessError.Validation, message, "تحقق من البيانات المدخلة.", field);
}
