using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Storage;
using Pharmacy.DAL.Data;

namespace Pharmacy.BLL.Services;

public sealed class ImageService : IImageService
{
    private readonly PharmacyDbContext _db;
    private readonly IFileStorage _storage;

    public ImageService(PharmacyDbContext db, IFileStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    public async Task<ImageContentDto> ReadProductAsync(ActorDto? actor, long productId, long imageId, CancellationToken cancellationToken = default)
    {
        if (productId <= 0 || imageId <= 0)
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        var row = await _db.ProductImages.AsNoTracking()
            .Where(i => i.Id == imageId && i.ProductId == productId)
            .Select(i => new { i.ObjectKey, ProductIsActive = i.Product.IsActive })
            .FirstOrDefaultAsync(cancellationToken);

        if (row == null)
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        var admin = actor is not null && actor.UserId != Guid.Empty && string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase);
        if (!row.ProductIsActive && !admin)
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        return await ReadByKeyAsync(row.ObjectKey, cancellationToken);
    }

    public async Task<ImageContentDto> ReadPrescriptionAsync(ActorDto actor, long orderId, long imageId, CancellationToken cancellationToken = default)
    {
        RequireStaffOrOwnerContext(actor);
        if (orderId <= 0 || imageId <= 0)
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        var row = await _db.PrescriptionImages.AsNoTracking()
            .Where(i => i.Id == imageId && i.OrderId == orderId)
            .Select(i => new { i.ObjectKey, i.Order.CustomerId })
            .FirstOrDefaultAsync(cancellationToken);

        if (row == null) throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");
        if (!CanReadOrder(actor, row.CustomerId))
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        return await ReadByKeyAsync(row.ObjectKey, cancellationToken);
    }

    public async Task<ImageContentDto> ReadRequestAsync(ActorDto actor, long requestId, long imageId, CancellationToken cancellationToken = default)
    {
        RequireStaffOrOwnerContext(actor);
        if (requestId <= 0 || imageId <= 0)
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        var row = await _db.ProductRequestImages.AsNoTracking()
            .Where(i => i.Id == imageId && i.RequestId == requestId)
            .Select(i => new { i.ObjectKey, i.Request.OrderId, CustomerId = i.Request.Order == null ? (Guid?)null : i.Request.Order.CustomerId })
            .FirstOrDefaultAsync(cancellationToken);

        if (row == null) throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");

        var isStaff = IsAdminOrPharmacist(actor);
        if (row.OrderId == null || row.CustomerId == null)
        {
            if (!isStaff) throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");
        }
        else if (!CanReadOrder(actor, row.CustomerId.Value))
        {
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");
        }

        return await ReadByKeyAsync(row.ObjectKey, cancellationToken);
    }

    public Task<ImageDto> ReplaceProductAsync(ActorDto actor, long productId, UploadDto input, CancellationToken cancellationToken = default)
        => throw new BusinessException(BusinessError.RuleViolation,
            "Use the product save flow to replace product images.",
            "استخدم شاشة حفظ المنتج لاستبدال صورة المنتج.");

    public Task RemoveProductAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default)
        => throw new BusinessException(BusinessError.RuleViolation,
            "Use the product save flow to remove product images.",
            "استخدم شاشة حفظ المنتج لإزالة صورة المنتج.");

    public Task<IReadOnlyList<ImageDto>> StoreOrderImagesAsync(ActorDto actor, long orderId, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default)
        => throw new BusinessException(BusinessError.RuleViolation,
            "Order image storage is handled by the checkout/order workflow.",
            "حفظ صور الطلب يتم من خلال سير عمل الطلب.");

    private async Task<ImageContentDto> ReadByKeyAsync(string objectKey, CancellationToken cancellationToken)
    {
        try
        {
            var (bytes, contentType) = await _storage.ReadAsync(objectKey, cancellationToken);
            if (bytes.Length == 0) throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");
            return new ImageContentDto(bytes, contentType);
        }
        catch (BusinessException) { throw; }
        catch (FileNotFoundException)
        {
            throw new BusinessException(BusinessError.NotFound, "Image was not found.", "الصورة غير موجودة.");
        }
        catch
        {
            throw new BusinessException(BusinessError.RuleViolation, "Image could not be read.", "تعذر قراءة الصورة.");
        }
    }

    private static void RequireStaffOrOwnerContext(ActorDto actor)
    {
        if (actor == null || actor.UserId == Guid.Empty)
            throw new BusinessException(BusinessError.Forbidden, "Authentication is required.", "يجب تسجيل الدخول.");
    }

    private static bool IsAdminOrPharmacist(ActorDto actor)
        => string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase)
        || string.Equals(actor.Role, "Pharmacist", StringComparison.OrdinalIgnoreCase);

    private static bool CanReadOrder(ActorDto actor, Guid customerId)
    {
        if (IsAdminOrPharmacist(actor)) return true;
        return string.Equals(actor.Role, "Customer", StringComparison.OrdinalIgnoreCase) && actor.UserId == customerId;
    }
}
