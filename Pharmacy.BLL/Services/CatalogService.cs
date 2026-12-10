using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Storage;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;

namespace Pharmacy.BLL.Services;

public sealed class CatalogService : ICatalogService
{
    private readonly PharmacyDbContext _db;
    private readonly IFileStorage _storage;

    public CatalogService(PharmacyDbContext db, IFileStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    public async Task<PageDto<ProductDto>> SearchAsync(ActorDto? actor, ProductFilterDto filter, CancellationToken cancellationToken = default)
    {
        filter ??= new ProductFilterDto();
        var page = filter.Page < 1 ? 1 : filter.Page;
        var pageSize = filter.PageSize < 1 ? 8 : Math.Min(filter.PageSize, 100);
        var admin = IsAdmin(actor);
        var includeInactive = filter.IncludeInactive && admin;

        IQueryable<Product> query = _db.Products.AsNoTracking()
            .Include(p => p.Categories)
            .Include(p => p.ProductImage);

        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(p => p.NameAr.Contains(term) || p.NameEn.Contains(term));
        }

        if (filter.CategoryId.HasValue)
        {
            var catId = filter.CategoryId.Value;
            query = query.Where(p => p.Categories.Any(c => c.Id == catId));
        }

        if (filter.BrandId.HasValue)
            query = query.Where(p => p.BrandId == filter.BrandId.Value);

        if (filter.AvailableOnly)
            query = query.Where(p => p.IsActive && p.IsAvailable);

        query = (filter.Sort ?? "featured").Trim().ToLowerInvariant() switch
        {
            "price" => query.OrderBy(p => p.Price).ThenBy(p => p.Id),
            "price-desc" => query.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
            "name" => filter.Arabic
                ? query.OrderBy(p => p.NameAr).ThenBy(p => p.Id)
                : query.OrderBy(p => p.NameEn).ThenBy(p => p.Id),
            _ => query.OrderBy(p => p.Id)
        };

        var total = await query.CountAsync(cancellationToken);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProductDto(
                p.Id, p.NameAr, p.NameEn, p.DescriptionAr, p.DescriptionEn, p.Price,
                p.Categories.Select(c => c.Id).ToList(),
                p.BrandId, p.MaxOrderQuantity, p.IsActive, p.IsAvailable,
                p.ProductImage == null ? null : new ImageDto(p.ProductImage.Id, p.NameEn)))
            .ToListAsync(cancellationToken);

        return new PageDto<ProductDto>(items, total, page, pageSize);
    }

    public async Task<ProductDto> GetAsync(ActorDto? actor, long id, bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            throw new BusinessException(BusinessError.Validation, "Product id is invalid.", "معرف المنتج غير صحيح.", "id");

        var admin = IsAdmin(actor);
        var showInactive = includeInactive && admin;

        var product = await _db.Products.AsNoTracking()
            .Include(p => p.Categories)
            .Include(p => p.ProductImage)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (product == null || (!showInactive && !product.IsActive))
            throw new BusinessException(BusinessError.NotFound, "Product was not found.", "المنتج غير موجود.");

        return Map(product);
    }

    public Task<ProductDto> CreateAsync(ActorDto actor, ProductInputDto input, CancellationToken cancellationToken = default)
        => SaveAsync(actor, null, input, cancellationToken);

    public Task<ProductDto> UpdateAsync(ActorDto actor, long id, ProductInputDto input, CancellationToken cancellationToken = default)
        => SaveAsync(actor, id, input, cancellationToken);

    private async Task<ProductDto> SaveAsync(ActorDto actor, long? id, ProductInputDto input, CancellationToken cancellationToken)
    {
        RequireAdmin(actor);
        if (input is null) throw new BusinessException(BusinessError.Validation, "Product data is required.", "بيانات المنتج مطلوبة.");

        var nameAr = RequireText(input.NameAr, 200, "NameAr", "Arabic name is required.", "الاسم العربي مطلوب.");
        var nameEn = RequireText(input.NameEn, 200, "NameEn", "English name is required.", "الاسم الإنجليزي مطلوب.");
        var descAr = TrimOptional(input.DescriptionAr);
        var descEn = TrimOptional(input.DescriptionEn);
        if (input.Price <= 0 || input.Price > 9999999999999999.99m)
            throw new BusinessException(BusinessError.Validation, "Price must be greater than zero.", "السعر يجب أن يكون أكبر من صفر.", "Price");
        if (input.MaxOrderQuantity.HasValue && input.MaxOrderQuantity.Value < 1)
            throw new BusinessException(BusinessError.Validation, "Maximum order quantity is invalid.", "الحد الأقصى للطلب غير صحيح.", "MaxOrderQuantity");

        var categoryIds = (input.CategoryIds ?? new List<int>()).Distinct().ToList();
        if (categoryIds.Count == 0)
            throw new BusinessException(BusinessError.Validation, "Select at least one category.", "اختر قسمًا واحدًا على الأقل.", "CategoryIds");

        var categories = await _db.Categories.Where(c => categoryIds.Contains(c.Id)).ToListAsync(cancellationToken);
        if (categories.Count != categoryIds.Count)
            throw new BusinessException(BusinessError.Validation, "One or more categories are invalid.", "أحد الأقسام المحددة غير صالح.", "CategoryIds");

        Brand? brand = null;
        if (input.BrandId.HasValue)
        {
            brand = await _db.Brands.FirstOrDefaultAsync(b => b.Id == input.BrandId.Value, cancellationToken);
            if (brand == null)
                throw new BusinessException(BusinessError.Validation, "Selected brand is invalid.", "العلامة التجارية المحددة غير صالحة.", "BrandId");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        string? oldObjectKey = null;
        string? newObjectKey = null;
        try
        {
            Product product;
            if (id.HasValue)
            {
                if (id.Value <= 0)
                    throw new BusinessException(BusinessError.Validation, "Product id is invalid.", "معرف المنتج غير صحيح.", "id");
                product = await _db.Products
                    .Include(p => p.Categories)
                    .Include(p => p.ProductImage)
                    .FirstOrDefaultAsync(p => p.Id == id.Value, cancellationToken)
                    ?? throw new BusinessException(BusinessError.NotFound, "Product was not found.", "المنتج غير موجود.");
            }
            else
            {
                product = new Product();
                _db.Products.Add(product);
            }

            product.NameAr = nameAr;
            product.NameEn = nameEn;
            product.DescriptionAr = descAr;
            product.DescriptionEn = descEn;
            product.Price = decimal.Round(input.Price, 2, MidpointRounding.AwayFromZero);
            product.BrandId = input.BrandId;
            product.MaxOrderQuantity = input.MaxOrderQuantity;
            product.IsActive = input.IsActive;
            product.IsAvailable = input.IsAvailable;

            // sync categories (many-to-many)
            var existing = product.Categories.Select(c => c.Id).ToHashSet();
            var desired = categoryIds.ToHashSet();
            var toRemove = product.Categories.Where(c => !desired.Contains(c.Id)).ToList();
            foreach (var c in toRemove) product.Categories.Remove(c);
            foreach (var c in categories.Where(c => !existing.Contains(c.Id))) product.Categories.Add(c);

            // Image handling
            if (input.RemoveImage && input.Image == null)
            {
                if (product.ProductImage != null)
                {
                    oldObjectKey = product.ProductImage.ObjectKey;
                    _db.ProductImages.Remove(product.ProductImage);
                    product.ProductImage = null;
                }
            }
            else if (input.Image != null)
            {
                var upload = ValidateImage(input.Image);
                newObjectKey = await _storage.SaveAsync("products", upload.SafeName, upload.ContentType, upload.Bytes, cancellationToken);

                if (product.ProductImage == null)
                {
                    product.ProductImage = new ProductImage { ObjectKey = newObjectKey };
                }
                else
                {
                    oldObjectKey = product.ProductImage.ObjectKey;
                    product.ProductImage.ObjectKey = newObjectKey;
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);

            // cleanup old blob after commit
            if (!string.IsNullOrWhiteSpace(oldObjectKey) && !string.Equals(oldObjectKey, newObjectKey, StringComparison.Ordinal))
            {
                try { await _storage.DeleteAsync(oldObjectKey, cancellationToken); } catch { /* best-effort cleanup */ }
            }

            // reload dto shape
            var saved = await _db.Products.AsNoTracking()
                .Include(p => p.Categories)
                .Include(p => p.ProductImage)
                .FirstAsync(p => p.Id == product.Id, cancellationToken);
            return Map(saved);
        }
        catch
        {
            if (!string.IsNullOrWhiteSpace(newObjectKey))
            {
                try { await _storage.DeleteAsync(newObjectKey, CancellationToken.None); } catch { /* compensate */ }
            }
            throw;
        }
    }

    private static ProductDto Map(Product p) => new(
        p.Id, p.NameAr, p.NameEn, p.DescriptionAr, p.DescriptionEn, p.Price,
        p.Categories.Select(c => c.Id).ToList(),
        p.BrandId, p.MaxOrderQuantity, p.IsActive, p.IsAvailable,
        p.ProductImage == null ? null : new ImageDto(p.ProductImage.Id, p.NameEn));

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

    private static string? TrimOptional(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static (string SafeName, string ContentType, byte[] Bytes) ValidateImage(UploadDto input)
    {
        if (input == null || input.Content == null || input.Content.Length == 0)
            throw new BusinessException(BusinessError.Validation, "Image file is required.", "ملف الصورة مطلوب.", "Image");
        if (input.Content.Length > 5 * 1024 * 1024)
            throw new BusinessException(BusinessError.Validation, "Image must be 5 MB or less.", "حجم الصورة يجب ألا يتجاوز 5 ميجابايت.", "Image");

        var contentType = DetectContentType(input.Content);
        if (contentType == null)
            throw new BusinessException(BusinessError.Validation, "Only PNG or JPEG images are allowed.", "مسموح فقط بصور PNG أو JPEG.", "Image");

        var safeName = Path.GetFileName(string.IsNullOrWhiteSpace(input.FileName) ? "product-image" : input.FileName.Trim());
        if (safeName.Length > 200) safeName = safeName[^200..];
        return (safeName, contentType, input.Content);
    }

    private static string? DetectContentType(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            return "image/png";
        return null;
    }
}


