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

    public Task<CategoryDto> CreateCategoryAsync(ActorDto actor, CategoryInputDto input, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin; validate Category input using DAL lengths (category/brand names200; zone names150) and valid nonnegative zone fee.
        // TODO 2: Prepare new Category with generated int ID; check unique Brand.Name or zone bilingual names as applicable.
        // TODO 3: Preserve Category ParentId/descriptions/DisplayOrder absent from the existing form; never overwrite them with invented values.
        // TODO 4: Save supported fields/activity without deleting historical references; return the updated typed DTO.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReferenceDataService.CreateCategoryAsync is not implemented.");
    }

    public Task<CategoryDto> UpdateCategoryAsync(ActorDto actor, int id, CategoryInputDto input, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin; validate Category input using DAL lengths (category/brand names200; zone names150) and valid nonnegative zone fee.
        // TODO 2: Load existing Category or raise NotFound; check unique Brand.Name or zone bilingual names as applicable.
        // TODO 3: Preserve Category ParentId/descriptions/DisplayOrder absent from the existing form; never overwrite them with invented values.
        // TODO 4: Save supported fields/activity without deleting historical references; return the updated typed DTO.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReferenceDataService.UpdateCategoryAsync is not implemented.");
    }

    public Task<BrandDto> CreateBrandAsync(ActorDto actor, BrandInputDto input, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin; validate Brand input using DAL lengths (category/brand names200; zone names150) and valid nonnegative zone fee.
        // TODO 2: Prepare new Brand with generated int ID; check unique Brand.Name or zone bilingual names as applicable.
        // TODO 3: Preserve Category ParentId/descriptions/DisplayOrder absent from the existing form; never overwrite them with invented values.
        // TODO 4: Save supported fields/activity without deleting historical references; return the updated typed DTO.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReferenceDataService.CreateBrandAsync is not implemented.");
    }

    public Task<BrandDto> UpdateBrandAsync(ActorDto actor, int id, BrandInputDto input, CancellationToken cancellationToken = default)
    {
        // TODO 1: Require Admin; validate Brand input using DAL lengths (category/brand names200; zone names150) and valid nonnegative zone fee.
        // TODO 2: Load existing Brand or raise NotFound; check unique Brand.Name or zone bilingual names as applicable.
        // TODO 3: Preserve Category ParentId/descriptions/DisplayOrder absent from the existing form; never overwrite them with invented values.
        // TODO 4: Save supported fields/activity without deleting historical references; return the updated typed DTO.
        // Forward cancellationToken to all EF/IO operations; use BusinessException for expected failures.
        throw new NotImplementedException("ReferenceDataService.UpdateBrandAsync is not implemented.");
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
}
