using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Storage;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;
using SkiaSharp;

namespace Pharmacy.BLL.Services;

public sealed class ImageService : IImageService
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxFiles = 5;
    private const long MaxPixels = 40_000_000;
    private readonly PharmacyDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IPrivateImageStorage _storage;
    private readonly IFileStorage _productStorage;

    public ImageService(PharmacyDbContext db, UserManager<ApplicationUser> users, IPrivateImageStorage storage, IFileStorage productStorage)
    {
        _db = db;
        _users = users;
        _storage = storage;
        _productStorage = productStorage;
    }

    public async Task<ImageContentDto> ReadProductAsync(ActorDto? actor, long productId, long imageId, CancellationToken cancellationToken = default)
    {
        if (productId <= 0 || imageId <= 0) throw NotFound();
        var image = await _db.ProductImages.AsNoTracking().Where(i => i.Id == imageId && i.ProductId == productId && i.Product.IsActive).Select(i => new { i.ObjectKey }).SingleOrDefaultAsync(cancellationToken);
        if (image is null)
        {
            // Inactive products are visible to active Admins only.
            var inactive = await _db.ProductImages.AsNoTracking().AnyAsync(i => i.Id == imageId && i.ProductId == productId, cancellationToken);
            if (!inactive || actor is null) throw NotFound();
            try { await RequireActorAsync(actor, [AppRoles.Admin], cancellationToken); }
            catch (BusinessException) { throw NotFound(); }
            image = await _db.ProductImages.AsNoTracking().Where(i => i.Id == imageId && i.ProductId == productId).Select(i => new { i.ObjectKey }).SingleAsync(cancellationToken);
        }
        var bytes = await ReadBytesAsync(image.ObjectKey, cancellationToken, fromCatalog: image.ObjectKey.StartsWith("products/", StringComparison.Ordinal));
        return new ImageContentDto(bytes, ValidateStored(bytes, image.ObjectKey));
    }

    public async Task<ImageContentDto> ReadPrescriptionAsync(ActorDto actor, long orderId, long imageId, CancellationToken cancellationToken = default)
    {
        if (orderId <= 0 || imageId <= 0) throw NotFound();
        var user = await RequireActorAsync(actor, [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
        var order = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => new { o.CustomerId }).SingleOrDefaultAsync(cancellationToken);
        // A customer can only open attachments of their own orders; anything else looks exactly like a missing image.
        if (order is null || actor.Role == AppRoles.Customer && order.CustomerId != user.Id) throw NotFound();
        var key = await _db.PrescriptionImages.AsNoTracking().Where(i => i.Id == imageId && i.OrderId == orderId).Select(i => i.ObjectKey).SingleOrDefaultAsync(cancellationToken);
        if (key is null) throw NotFound();
        var bytes = await ReadBytesAsync(key, cancellationToken);
        return new ImageContentDto(bytes, ValidateStored(bytes, key));
    }

    public async Task<ImageContentDto> ReadRequestAsync(ActorDto actor, long requestId, long imageId, CancellationToken cancellationToken = default)
    {
        if (requestId <= 0 || imageId <= 0) throw NotFound();
        var user = await RequireActorAsync(actor, [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
        var owner = await _db.ProductRequests.AsNoTracking().Where(r => r.Id == requestId)
            .Select(r => new { r.OrderId, r.CustomerId, ParentCustomerId = r.Order == null ? (Guid?)null : r.Order.CustomerId }).SingleOrDefaultAsync(cancellationToken);
        if (owner is null || actor.Role == AppRoles.Customer && owner.CustomerId != user.Id && owner.ParentCustomerId != user.Id) throw NotFound();
        var key = await _db.ProductRequestImages.AsNoTracking().Where(i => i.Id == imageId && i.RequestId == requestId).Select(i => i.ObjectKey).SingleOrDefaultAsync(cancellationToken);
        if (key is null) throw NotFound();
        var bytes = await ReadBytesAsync(key, cancellationToken);
        return new ImageContentDto(bytes, ValidateStored(bytes, key));
    }

    public async Task<ImageDto> ReplaceProductAsync(ActorDto actor, long productId, UploadDto input, CancellationToken cancellationToken = default)
    {
        await RequireActorAsync(actor, [AppRoles.Admin], cancellationToken);
        var product = await _db.Products.Include(p => p.ProductImage).SingleOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null) throw NotFound();
        var validated = Validate(input);
        var newKey = await _storage.PutAsync(validated.Bytes, validated.Extension, cancellationToken);
        var oldKey = product.ProductImage?.ObjectKey;
        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
            if (product.ProductImage is null) product.ProductImage = new ProductImage { ObjectKey = newKey };
            else product.ProductImage.ObjectKey = newKey;
            await _db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        catch { await _storage.DeleteAsync(newKey, CancellationToken.None); throw; }
        if (oldKey is not null) await DeleteBestEffortAsync(oldKey, cancellationToken);
        return new ImageDto(product.ProductImage!.Id, SafeName(input.FileName, validated.Extension));
    }

    public async Task RemoveProductAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default)
    {
        await RequireActorAsync(actor, [AppRoles.Admin], cancellationToken);
        var product = await _db.Products.Include(p => p.ProductImage).SingleOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null) throw NotFound();
        if (product.ProductImage is null) return;
        var oldKey = product.ProductImage.ObjectKey;
        _db.ProductImages.Remove(product.ProductImage);
        await _db.SaveChangesAsync(cancellationToken);
        await DeleteBestEffortAsync(oldKey, cancellationToken);
    }

    internal async Task StageOrderImagesAsync(Order order, IReadOnlyList<UploadDto> images, List<string> keys, CancellationToken ct)
    {
        var validated = images.Select(image => order.OrderType == OrderType.Prescription
            ? ValidatePrescriptionUpload(image) : Validate(image)).ToList();
        foreach (var image in validated)
        {
            var key = await _storage.PutAsync(image.Bytes, image.Extension, ct);
            keys.Add(key);
            if (order.OrderType == OrderType.Prescription)
                order.PrescriptionImages.Add(new PrescriptionImage { ObjectKey = key });
            else
                order.ProductRequests.Single().ProductRequestImages.Add(new ProductRequestImage { ObjectKey = key });
        }
    }

    internal async Task DeleteUncommittedOrderImagesAsync(IEnumerable<string> keys)
    {
        foreach (var key in keys) await DeleteBestEffortAsync(key, CancellationToken.None);
    }

    private static (byte[] Bytes, string Extension, string ContentType, string FileName) ValidatePrescriptionUpload(UploadDto input)
    {
        var decoded = Validate(input);
        var extension = Path.GetExtension(input.FileName);
        var matchingExtension = decoded.Extension == "png"
            ? string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
            : string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
        if (!matchingExtension || !string.Equals(input.ContentType, decoded.ContentType, StringComparison.OrdinalIgnoreCase))
            throw Invalid("The prescription file extension and type must match its PNG or JPEG content.");
        return decoded;
    }

    public async Task<IReadOnlyList<ImageDto>> StoreOrderImagesAsync(ActorDto actor, long orderId, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default)
    {
        var user = await RequireActorAsync(actor, [AppRoles.Customer], cancellationToken);
        if (orderId <= 0 || images is null || images.Count > MaxFiles) throw Invalid("Upload between 1 and 5 valid images.");
        var order = await _db.Orders.SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerId == user.Id, cancellationToken);
        if (order is null || order.Status != OrderStatus.PendingReview || order.OrderType is not (OrderType.Prescription or OrderType.Manual)) throw NotFound();
        if (order.OrderType == OrderType.Prescription && images.Count < 1) throw Invalid("A prescription order needs 1 to 5 images.");

        ProductRequest? request = null;
        int existing;
        if (order.OrderType == OrderType.Manual)
        {
            request = await _db.ProductRequests.SingleOrDefaultAsync(r => r.OrderId == orderId, cancellationToken);
            if (request is null) throw new BusinessException(BusinessError.InvalidState, "The manual order has no linked request.", "الطلب اليدوي غير مرتبط بطلب منتج.");
            existing = await _db.ProductRequestImages.CountAsync(i => i.RequestId == request.Id, cancellationToken);
        }
        else existing = await _db.PrescriptionImages.CountAsync(i => i.OrderId == orderId, cancellationToken);
        if (existing + images.Count > MaxFiles) throw Invalid("An order can have at most five images.");

        var validated = images.Select(image => order.OrderType == OrderType.Prescription ? ValidatePrescriptionUpload(image) : Validate(image)).ToList(); // Reject every bad file before writing any object.
        var keys = new List<string>();
        try
        {
            foreach (var image in validated) keys.Add(await _storage.PutAsync(image.Bytes, image.Extension, cancellationToken));
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
            if (order.OrderType == OrderType.Prescription)
                foreach (var key in keys) _db.PrescriptionImages.Add(new PrescriptionImage { OrderId = orderId, ObjectKey = key });
            else
                foreach (var key in keys) _db.ProductRequestImages.Add(new ProductRequestImage { RequestId = request!.Id, ObjectKey = key });
            await _db.SaveChangesAsync(cancellationToken);
            var ids = order.OrderType == OrderType.Prescription
                ? await _db.PrescriptionImages.Where(i => i.OrderId == orderId && keys.Contains(i.ObjectKey)).Select(i => new { i.Id, i.ObjectKey }).ToListAsync(cancellationToken)
                : await _db.ProductRequestImages.Where(i => i.RequestId == request!.Id && keys.Contains(i.ObjectKey)).Select(i => new { i.Id, i.ObjectKey }).ToListAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return ids.Select(i => new ImageDto(i.Id, SafeName(validated[keys.IndexOf(i.ObjectKey)].FileName, Extension(i.ObjectKey)))).ToList();
        }
        catch
        {
            foreach (var key in keys) await DeleteBestEffortAsync(key, CancellationToken.None);
            throw;
        }
    }

    public async Task<IReadOnlyList<ImageDto>> StoreRequestImagesAsync(ActorDto actor, long requestId, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default)
    {
        var user = await RequireActorAsync(actor, [AppRoles.Customer], cancellationToken);
        if (requestId <= 0 || images is null || images.Count > MaxFiles) throw Invalid("Upload no more than 5 valid images.");
        var request = await _db.ProductRequests.SingleOrDefaultAsync(r => r.Id == requestId && r.CustomerId == user.Id, cancellationToken);
        if (request is null || request.Status != ProductRequestStatus.Pending) throw NotFound();
        var existing = await _db.ProductRequestImages.CountAsync(i => i.RequestId == requestId, cancellationToken);
        if (existing + images.Count > MaxFiles) throw Invalid("A request can have at most five images.");

        var validated = images.Select(Validate).ToList();
        var keys = new List<string>();
        try
        {
            foreach (var image in validated) keys.Add(await _storage.PutAsync(image.Bytes, image.Extension, cancellationToken));
            await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
            foreach (var key in keys) _db.ProductRequestImages.Add(new ProductRequestImage { RequestId = requestId, ObjectKey = key });
            await _db.SaveChangesAsync(cancellationToken);
            var rows = await _db.ProductRequestImages.Where(i => i.RequestId == requestId && keys.Contains(i.ObjectKey)).Select(i => new { i.Id, i.ObjectKey }).ToListAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return rows.Select(i => new ImageDto(i.Id, SafeName(validated[keys.IndexOf(i.ObjectKey)].FileName, Extension(i.ObjectKey)))).ToList();
        }
        catch
        {
            foreach (var key in keys) await DeleteBestEffortAsync(key, CancellationToken.None);
            throw;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------

    private async Task<ApplicationUser> RequireActorAsync(ActorDto actor, string[] allowedRoles, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || !allowedRoles.Contains(actor.Role, StringComparer.Ordinal)) throw Forbidden();
        var user = await _users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var roles = await _users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != actor.Role) throw Forbidden();
        return user;
    }

    /// <summary>A missing or malformed storage object is reported as NotFound instead of leaking an I/O exception.</summary>
    private async Task<byte[]> ReadBytesAsync(string key, CancellationToken ct, bool fromCatalog = false)
    {
        try
        {
            if (fromCatalog) return (await _productStorage.ReadAsync(key, ct)).Content;
            return await _storage.ReadAsync(key, ct);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or InvalidDataException) { throw NotFound(); }
    }

    private static (byte[] Bytes, string Extension, string ContentType, string FileName) Validate(UploadDto? input)
    {
        if (input is null || input.Content is null || input.Content.Length is 0 or > MaxBytes) throw Invalid("Each image must be no larger than 5 MB.");
        try
        {
            using var data = SKData.CreateCopy(input.Content);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg)) throw Invalid("Only valid PNG and JPEG images are allowed.");
            var info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > MaxPixels) throw Invalid("The image dimensions are invalid or too large.");
            using var decoded = SKBitmap.Decode(data); // Force a full decode so corrupt/truncated payloads are not persisted.
            if (decoded is null || decoded.Width != info.Width || decoded.Height != info.Height) throw Invalid("The uploaded image could not be decoded.");
            var ext = codec.EncodedFormat == SKEncodedImageFormat.Png ? "png" : "jpg";
            return (input.Content, ext, ext == "png" ? "image/png" : "image/jpeg", SafeName(input.FileName, ext));
        }
        catch (BusinessException) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { throw Invalid("The uploaded file is not a valid PNG or JPEG image."); }
    }

    private static string ValidateStored(byte[] bytes, string key)
    {
        var valid = Validate(new UploadDto(key, "", bytes));
        if (valid.Extension != Extension(key)) throw NotFound();
        return valid.ContentType;
    }

    private static string Extension(string key) => key.EndsWith(".png", StringComparison.Ordinal) ? "png" : "jpg";

    private static string SafeName(string? name, string extension)
    {
        var basename = Path.GetFileName(name ?? "");
        var clean = new string(basename.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.').Take(80).ToArray()).Trim('.');
        if (string.IsNullOrWhiteSpace(clean)) clean = "image";
        return Path.ChangeExtension(clean, extension);
    }

    private async Task DeleteBestEffortAsync(string key, CancellationToken ct)
    {
        try
        {
            if (key.StartsWith("products/", StringComparison.Ordinal))
                await _productStorage.DeleteAsync(key, ct);
            else
                await _storage.DeleteAsync(key, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { /* the database commit is authoritative; orphans can be swept later */ }
    }

    private static BusinessException Invalid(string message) => new(BusinessError.Validation, message, "تعذر رفع الصورة. تحقق من الملف.");
    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
    private static BusinessException NotFound() => new(BusinessError.NotFound, "The requested image was not found.", "الصورة غير موجودة.");
}
