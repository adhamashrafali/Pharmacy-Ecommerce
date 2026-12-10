using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed class ReferenceDataService : IReferenceDataService
{
    private readonly PharmacyDbContext _db;

    public ReferenceDataService(PharmacyDbContext db)
    {
        _db = db;
    }

    public async Task<ReferenceDataDto> GetAsync(ActorDto? actor, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        var admin = IsAdmin(actor);
        var showInactive = includeInactive && admin;

        var categories = await _db.Categories.AsNoTracking()
            .Where(c => showInactive || c.IsActive)
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.NameEn).ThenBy(c => c.Id)
            .Select(c => new CategoryDto(c.Id, c.NameAr, c.NameEn, c.IsActive, c.ParentId, c.DescriptionAr, c.DescriptionEn, c.DisplayOrder))
            .ToListAsync(cancellationToken);

        var brands = await _db.Brands.AsNoTracking()
            .Where(b => showInactive || b.IsActive)
            .OrderBy(b => b.Name).ThenBy(b => b.Id)
            .Select(b => new BrandDto(b.Id, b.Name, b.IsActive))
            .ToListAsync(cancellationToken);

        var zones = await _db.DeliveryZones.AsNoTracking()
            .Where(z => showInactive || z.IsActive)
            .OrderBy(z => z.NameEn).ThenBy(z => z.Id)
            .Select(z => new DeliveryZoneDto(z.Id, z.NameAr, z.NameEn, z.Fee, z.IsActive))
            .ToListAsync(cancellationToken);

        return new ReferenceDataDto(categories, brands, zones);
    }

    public Task<CategoryDto> CreateCategoryAsync(ActorDto actor, CategoryInputDto input, CancellationToken cancellationToken = default)
        => SaveCategoryAsync(actor, null, input, cancellationToken);

    public Task<CategoryDto> UpdateCategoryAsync(ActorDto actor, int id, CategoryInputDto input, CancellationToken cancellationToken = default)
        => SaveCategoryAsync(actor, id, input, cancellationToken);

    public Task<BrandDto> CreateBrandAsync(ActorDto actor, BrandInputDto input, CancellationToken cancellationToken = default)
        => SaveBrandAsync(actor, null, input, cancellationToken);

    public Task<BrandDto> UpdateBrandAsync(ActorDto actor, int id, BrandInputDto input, CancellationToken cancellationToken = default)
        => SaveBrandAsync(actor, id, input, cancellationToken);

    public Task<DeliveryZoneDto> CreateDeliveryZoneAsync(ActorDto actor, DeliveryZoneInputDto input, CancellationToken cancellationToken = default)
        => SaveZoneAsync(actor, null, input, cancellationToken);

    public Task<DeliveryZoneDto> UpdateDeliveryZoneAsync(ActorDto actor, int id, DeliveryZoneInputDto input, CancellationToken cancellationToken = default)
        => SaveZoneAsync(actor, id, input, cancellationToken);

    private async Task<CategoryDto> SaveCategoryAsync(ActorDto actor, int? id, CategoryInputDto input, CancellationToken cancellationToken)
    {
        RequireAdmin(actor);
        var nameAr = RequireText(input.NameAr, 200, "NameAr", "Arabic name is required.", "الاسم العربي مطلوب.");
        var nameEn = RequireText(input.NameEn, 200, "NameEn", "English name is required.", "الاسم الإنجليزي مطلوب.");

        Category entity;
        if (id.HasValue)
        {
            entity = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id.Value, cancellationToken)
                ?? throw new BusinessException(BusinessError.NotFound, "Category was not found.", "القسم غير موجود.");
        }
        else
        {
            entity = new Category();
            _db.Categories.Add(entity);
        }

        entity.NameAr = nameAr;
        entity.NameEn = nameEn;
        entity.IsActive = input.IsActive;
        // Preserve ParentId/Description*/DisplayOrder when updating existing row (not in form contract).

        await _db.SaveChangesAsync(cancellationToken);
        return new CategoryDto(entity.Id, entity.NameAr, entity.NameEn, entity.IsActive, entity.ParentId, entity.DescriptionAr, entity.DescriptionEn, entity.DisplayOrder);
    }

    private async Task<BrandDto> SaveBrandAsync(ActorDto actor, int? id, BrandInputDto input, CancellationToken cancellationToken)
    {
        RequireAdmin(actor);
        var name = RequireText(input.Name, 200, "Name", "Brand name is required.", "اسم العلامة التجارية مطلوب.");

        var duplicate = await _db.Brands.AnyAsync(b => b.Name == name && (!id.HasValue || b.Id != id.Value), cancellationToken);
        if (duplicate)
            throw new BusinessException(BusinessError.Validation, "Brand name already exists.", "اسم العلامة التجارية موجود بالفعل.", "Name");

        Brand entity;
        if (id.HasValue)
        {
            entity = await _db.Brands.FirstOrDefaultAsync(b => b.Id == id.Value, cancellationToken)
                ?? throw new BusinessException(BusinessError.NotFound, "Brand was not found.", "العلامة التجارية غير موجودة.");
        }
        else
        {
            entity = new Brand();
            _db.Brands.Add(entity);
        }

        entity.Name = name;
        entity.IsActive = input.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
        return new BrandDto(entity.Id, entity.Name, entity.IsActive);
    }

    private async Task<DeliveryZoneDto> SaveZoneAsync(ActorDto actor, int? id, DeliveryZoneInputDto input, CancellationToken cancellationToken)
    {
        RequireAdmin(actor);
        var nameAr = RequireText(input.NameAr, 150, "NameAr", "Arabic zone name is required.", "اسم منطقة التوصيل بالعربية مطلوب.");
        var nameEn = RequireText(input.NameEn, 150, "NameEn", "English zone name is required.", "اسم منطقة التوصيل بالإنجليزية مطلوب.");
        if (input.Fee < 0 || input.Fee > 9999999999999999.99m)
            throw new BusinessException(BusinessError.Validation, "Delivery fee is invalid.", "رسوم التوصيل غير صحيحة.", "Fee");

        var duplicate = await _db.DeliveryZones.AnyAsync(z => (!id.HasValue || z.Id != id.Value) && (z.NameAr == nameAr || z.NameEn == nameEn), cancellationToken);
        if (duplicate)
            throw new BusinessException(BusinessError.Validation, "Delivery zone name already exists.", "اسم منطقة التوصيل موجود بالفعل.", "NameEn");

        DeliveryZone entity;
        if (id.HasValue)
        {
            entity = await _db.DeliveryZones.FirstOrDefaultAsync(z => z.Id == id.Value, cancellationToken)
                ?? throw new BusinessException(BusinessError.NotFound, "Delivery zone was not found.", "منطقة التوصيل غير موجودة.");
        }
        else
        {
            entity = new DeliveryZone();
            _db.DeliveryZones.Add(entity);
        }

        entity.NameAr = nameAr;
        entity.NameEn = nameEn;
        entity.Fee = decimal.Round(input.Fee, 2, MidpointRounding.AwayFromZero);
        entity.IsActive = input.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
        return new DeliveryZoneDto(entity.Id, entity.NameAr, entity.NameEn, entity.Fee, entity.IsActive);
    }

    private static void RequireAdmin(ActorDto actor)
    {
        if (actor is null || actor.UserId == Guid.Empty)
            throw new BusinessException(BusinessError.Forbidden, "Authentication is required.", "يجب تسجيل الدخول.");
        if (!string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException(BusinessError.Forbidden, "Admin access is required.", "صلاحية المدير مطلوبة.");
    }

    private static bool IsAdmin(ActorDto? actor)
        => actor is not null && actor.UserId != Guid.Empty && string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase);

    private static string RequireText(string? value, int maxLength, string field, string messageEn, string messageAr)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new BusinessException(BusinessError.Validation, messageEn, messageAr, field);
        if (trimmed.Length > maxLength)
            throw new BusinessException(BusinessError.Validation, $"{field} is too long.", "القيمة أطول من الحد المسموح.", field);
        return trimmed;
    }
}
