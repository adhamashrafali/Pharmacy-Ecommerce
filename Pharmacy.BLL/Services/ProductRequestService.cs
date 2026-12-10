using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pharmacy.BLL.Configuration;
using Pharmacy.BLL.DTOs;
using Pharmacy.BLL.Exceptions;
using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Internal;
using Pharmacy.DAL.Data;
using Pharmacy.DAL.Entities;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Services;

public sealed class ProductRequestService(PharmacyDbContext db, UserManager<ApplicationUser> users, IImageService images, IOptions<IdentityPolicyOptions> policy) : IProductRequestService
{
    private const string ImageOnlyDescription = "Customer attached product image(s)";
    private static readonly string[] RequestRoles = [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist];
    private static readonly string[] StaffRoles = [AppRoles.Admin, AppRoles.Pharmacist];

    public async Task<ProductRequestDto> SubmitAsync(ActorDto actor, SubmitManualRequestDto input, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, [AppRoles.Customer], cancellationToken);
        RequireVerifiedPhone(user);
        ArgumentNullException.ThrowIfNull(input);
        var description = input.Description?.Trim() ?? "";
        if (description.Length > 1000 || input.Images is null || input.Images.Count > 5 || string.IsNullOrWhiteSpace(description) && input.Images.Count == 0)
            throw Invalid("Enter a product description or attach up to five images.", "Description");

        var request = new ProductRequest
        {
            CustomerId = user.Id,
            Description = string.IsNullOrWhiteSpace(description) ? ImageOnlyDescription : description,
            Status = ProductRequestStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
        db.ProductRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        IReadOnlyList<ImageDto> stored = Array.Empty<ImageDto>();
        try
        {
            if (input.Images.Count > 0) stored = await images.StoreRequestImagesAsync(actor, request.Id, input.Images, cancellationToken);
        }
        catch
        {
            // Bad images must not leave an empty request behind.
            db.ProductRequests.Remove(request);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        return await ProjectAsync(request.Id, stored, cancellationToken);
    }

    public async Task<ProductRequestDto> SubmitForManualOrderAsync(ActorDto actor, long orderId, string description, IReadOnlyList<UploadDto> uploads, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, [AppRoles.Customer], cancellationToken);
        RequireVerifiedPhone(user);
        var text = description?.Trim() ?? "";
        if (orderId <= 0 || text.Length > 1000 || uploads is null || uploads.Count > 5 || string.IsNullOrWhiteSpace(text) && uploads.Count == 0)
            throw Invalid("Provide request details or at least one image.", "Description");
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerId == user.Id, cancellationToken);
        if (order is null || order.OrderType != OrderType.Manual || order.Status != OrderStatus.PendingReview) throw NotFound();
        if (await db.ProductRequests.AnyAsync(r => r.OrderId == orderId, cancellationToken))
            throw new BusinessException(BusinessError.RuleViolation, "A product request already exists for this order.", "يوجد طلب منتج مرتبط بهذا الطلب بالفعل.");

        var request = new ProductRequest { OrderId = orderId, CustomerId = user.Id, Description = string.IsNullOrWhiteSpace(text) ? ImageOnlyDescription : text, Status = ProductRequestStatus.Pending, CreatedAt = DateTime.UtcNow };
        db.ProductRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            var stored = uploads.Count == 0 ? Array.Empty<ImageDto>() : (await images.StoreOrderImagesAsync(actor, orderId, uploads, cancellationToken)).ToArray();
            return await ProjectAsync(request.Id, stored, cancellationToken);
        }
        catch
        {
            db.ProductRequests.Remove(request);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Customers see only their own requests; staff see everything (without owner details - use <see cref="QueueAsync"/> for those).</summary>
    public async Task<PageDto<ProductRequestDto>> SearchAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var user = await RequireAsync(actor, RequestRoles, cancellationToken);
        ValidatePaging(status, page, pageSize);
        var query = db.ProductRequests.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        if (actor.Role == AppRoles.Customer) query = query.Where(r => (r.OrderId == null ? r.CustomerId : r.Order!.CustomerId) == user.Id);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.Include(r => r.ProductRequestImages)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PageDto<ProductRequestDto>(rows.Select(IdentityMappings.ToRequestDto).ToList(), total, page, pageSize);
    }

    public async Task<PageDto<StaffProductRequestDto>> QueueAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, StaffRoles, cancellationToken);
        ValidatePaging(status, page, pageSize);
        var query = db.ProductRequests.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.Include(r => r.ProductRequestImages).Include(r => r.Order)
            .OrderBy(r => r.Status == ProductRequestStatus.Pending ? 0 : 1).ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PageDto<StaffProductRequestDto>(await WithOwnersAsync(rows, cancellationToken), total, page, pageSize);
    }

    public async Task<StaffProductRequestDto> GetForStaffAsync(ActorDto actor, long requestId, CancellationToken cancellationToken = default)
    {
        await RequireAsync(actor, StaffRoles, cancellationToken);
        if (requestId <= 0) throw NotFound();
        var request = await db.ProductRequests.AsNoTracking().Include(r => r.ProductRequestImages).Include(r => r.Order)
            .SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        if (request is null) throw NotFound();
        return (await WithOwnersAsync([request], cancellationToken))[0];
    }

    public async Task<ProductRequestDto> ReviewAsync(ActorDto actor, long requestId, ProductRequestStatus decision, string? notes, CancellationToken cancellationToken = default)
    {
        var reviewer = await RequireAsync(actor, StaffRoles, cancellationToken);
        var clean = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (requestId <= 0 || decision is not (ProductRequestStatus.Approved or ProductRequestStatus.Rejected) || clean?.Length > 1000)
            throw Invalid("Choose Approved or Rejected and keep notes under 1000 characters.", "Notes");
        if (decision == ProductRequestStatus.Rejected && clean is null)
            throw Invalid("Explain the reason for rejecting the request.", "Notes");

        // Linked requests are reviewed through the order editor so both statuses change together.
        var now = DateTime.UtcNow;
        var affected = await db.ProductRequests.Where(r => r.Id == requestId && r.OrderId == null && r.Status == ProductRequestStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, decision)
                .SetProperty(r => r.ReviewedBy, reviewer.Id)
                .SetProperty(r => r.ReviewedAt, now)
                .SetProperty(r => r.ReviewNotes, clean), cancellationToken);
        if (affected == 0)
        {
            var request = await db.ProductRequests.AsNoTracking()
                .Where(r => r.Id == requestId).Select(r => new { r.OrderId }).SingleOrDefaultAsync(cancellationToken);
            if (request is null) throw NotFound();
            if (request.OrderId.HasValue)
                throw new BusinessException(BusinessError.InvalidState, "Review this request through its linked order.", "راجع هذا الطلب من خلال الطلب المرتبط به.");
            throw new BusinessException(BusinessError.InvalidState, "This request has already been reviewed.", "تمت مراجعة هذا الطلب بالفعل.");
        }
        return await ProjectAsync(requestId, null, cancellationToken);
    }

    // ---------------------------------------------------------------------------------------------------------------------

    private async Task<List<StaffProductRequestDto>> WithOwnersAsync(IReadOnlyList<ProductRequest> requests, CancellationToken ct)
    {
        var ownerIds = requests.Select(r => r.Order?.CustomerId ?? r.CustomerId).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        var owners = ownerIds.Count == 0
            ? new Dictionary<Guid, (string Name, string? Phone, string? Email)>()
            : (await db.Users.AsNoTracking().Where(u => ownerIds.Contains(u.Id)).Select(u => new { u.Id, u.FirstName, u.LastName, u.PhoneNumber, u.Email }).ToListAsync(ct))
                .ToDictionary(u => u.Id, u => (Name: $"{u.FirstName} {u.LastName}".Trim(), Phone: u.PhoneNumber, Email: u.Email));
        return requests.Select(r =>
        {
            var ownerId = r.Order?.CustomerId ?? r.CustomerId;
            var found = ownerId.HasValue && owners.TryGetValue(ownerId.Value, out var o) ? o : default;
            return new StaffProductRequestDto(IdentityMappings.ToRequestDto(r), ownerId, ownerId.HasValue ? found.Name : null, found.Phone, found.Email, r.Order?.Status,
                r.Order is { } order ? IdentityMappings.ToShippingDto(order) : null);
        }).ToList();
    }

    private async Task<ProductRequestDto> ProjectAsync(long id, IReadOnlyList<ImageDto>? uploaded, CancellationToken ct)
    {
        var request = await db.ProductRequests.AsNoTracking().Include(r => r.ProductRequestImages).SingleAsync(r => r.Id == id, ct);
        var dto = IdentityMappings.ToRequestDto(request);
        return uploaded is { Count: > 0 } ? dto with { Images = uploaded } : dto;
    }

    private void RequireVerifiedPhone(ApplicationUser user)
    {
        if (policy.Value.RequireVerifiedPhoneForOrders && !user.PhoneNumberConfirmed)
            throw new BusinessException(BusinessError.RuleViolation, "Verify your phone number before sending a request.", "أكّد رقم هاتفك قبل إرسال الطلب.", "Phone");
    }

    private static void ValidatePaging(ProductRequestStatus? status, int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || status.HasValue && !Enum.IsDefined(status.Value)) throw Invalid("The request filter is invalid.");
    }

    private async Task<ApplicationUser> RequireAsync(ActorDto actor, string[] allowed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (actor is null || actor.UserId == Guid.Empty || !allowed.Contains(actor.Role, StringComparer.Ordinal)) throw Forbidden();
        var user = await users.FindByIdAsync(actor.UserId.ToString());
        if (user is null || !user.IsActive) throw Forbidden();
        var roles = await users.GetRolesAsync(user);
        if (roles.Count != 1 || roles[0] != actor.Role) throw Forbidden();
        return user;
    }

    private static BusinessException Invalid(string text, string? field = null) => new(BusinessError.Validation, text, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
    private static BusinessException NotFound() => new(BusinessError.NotFound, "The product request was not found.", "طلب المنتج غير موجود.");
}


//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using Pharmacy.BLL.DTOs;
//using Pharmacy.BLL.Exceptions;
//using Pharmacy.BLL.Interfaces;
//using Pharmacy.DAL.Data;
//using Pharmacy.DAL.Entities;
//using Pharmacy.DAL.Enums;

//namespace Pharmacy.BLL.Services;

//public sealed class ProductRequestService(PharmacyDbContext db, UserManager<ApplicationUser> users, IImageService images) : IProductRequestService
//{
//    private static readonly string[] RequestRoles = [AppRoles.Customer, AppRoles.Admin, AppRoles.Pharmacist];

//    public async Task<ProductRequestDto> SubmitAsync(ActorDto actor, SubmitManualRequestDto input, CancellationToken cancellationToken = default)
//    {
//        var user = await RequireAsync(actor, [AppRoles.Customer], cancellationToken);
//        var description = input.Description?.Trim() ?? "";
//        if (description.Length > 1000 || input.Images is null || input.Images.Count > 5 || string.IsNullOrWhiteSpace(description) && input.Images.Count == 0) throw Invalid("Enter a product description or attach up to five images.");
//        var now = DateTime.UtcNow;
//        var request = new ProductRequest
//        {
//            CustomerId = user.Id,
//            Description = string.IsNullOrWhiteSpace(description) ? "Customer attached product image(s)" : description,
//            Status = ProductRequestStatus.Pending,
//            CreatedAt = now
//        };
//        db.ProductRequests.Add(request);
//        await db.SaveChangesAsync(cancellationToken);
//        IReadOnlyList<ImageDto> stored = Array.Empty<ImageDto>();
//        try
//        {
//            if (input.Images.Count > 0) stored = await images.StoreRequestImagesAsync(actor, request.Id, input.Images, cancellationToken);
//        }
//        catch
//        {
//            db.ProductRequests.Remove(request);
//            await db.SaveChangesAsync(CancellationToken.None);
//            throw;
//        }
//        return await ProjectAsync(request.Id, stored, cancellationToken);
//    }

//    public async Task<ProductRequestDto> SubmitForManualOrderAsync(ActorDto actor, long orderId, string description, IReadOnlyList<UploadDto> uploads, CancellationToken cancellationToken = default)
//    {
//        var user = await RequireAsync(actor, [AppRoles.Customer], cancellationToken);
//        var text = description?.Trim() ?? "";
//        if (orderId <= 0 || text.Length > 1000 || uploads is null || uploads.Count > 5 || string.IsNullOrWhiteSpace(text) && uploads.Count == 0) throw Invalid("Provide request details or at least one image.");
//        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.CustomerId == user.Id, cancellationToken);
//        if (order is null || order.OrderType != OrderType.Manual || order.Status != OrderStatus.PendingReview) throw NotFound();
//        if (await db.ProductRequests.AnyAsync(r => r.OrderId == orderId, cancellationToken)) throw new BusinessException(BusinessError.RuleViolation, "A product request already exists for this order.", "يوجد طلب منتج مرتبط بهذا الطلب بالفعل.");

//        var request = new ProductRequest { OrderId = orderId, CustomerId = user.Id, Description = string.IsNullOrWhiteSpace(text) ? "Customer attached product image(s)" : text, Status = ProductRequestStatus.Pending, CreatedAt = DateTime.UtcNow };
//        db.ProductRequests.Add(request);
//        await db.SaveChangesAsync(cancellationToken);
//        try
//        {
//            var stored = uploads.Count == 0 ? Array.Empty<ImageDto>() : (await images.StoreOrderImagesAsync(actor, orderId, uploads, cancellationToken)).ToArray();
//            return await ProjectAsync(request.Id, stored, cancellationToken);
//        }
//        catch
//        {
//            db.ProductRequests.Remove(request);
//            await db.SaveChangesAsync(CancellationToken.None);
//            throw;
//        }
//    }

//    public async Task<PageDto<ProductRequestDto>> SearchAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
//    {
//        var user = await RequireAsync(actor, RequestRoles, cancellationToken);
//        if (page < 1 || pageSize is < 1 or > 100 || status.HasValue && !Enum.IsDefined(status.Value)) throw Invalid("The request filter is invalid.");
//        var query = db.ProductRequests.AsNoTracking().AsQueryable();
//        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
//        if (actor.Role == AppRoles.Customer) query = query.Where(r => (r.OrderId == null ? r.CustomerId : r.Order!.CustomerId) == user.Id);
//        var total = await query.CountAsync(cancellationToken);
//        var requests = await query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize)
//            .Select(r => new { r.Id, r.OrderId, r.Description, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes, r.CreatedAt, Images = r.ProductRequestImages.Select(i => new ImageDto(i.Id, i.ObjectKey.EndsWith(".png") ? "image.png" : "image.jpg")).ToList() })
//            .ToListAsync(cancellationToken);
//        var result = requests.Select(r => new ProductRequestDto(r.Id, r.OrderId, r.Description, r.Status, r.ReviewedBy, r.ReviewedAt, r.ReviewNotes, r.CreatedAt, r.Images)).ToList();
//        return new PageDto<ProductRequestDto>(result, total, page, pageSize);
//    }

//    public async Task<ProductRequestDto> ReviewAsync(ActorDto actor, long requestId, ProductRequestStatus decision, string? notes, CancellationToken cancellationToken = default)
//    {
//        var reviewer = await RequireAsync(actor, [AppRoles.Admin, AppRoles.Pharmacist], cancellationToken);
//        if (requestId <= 0 || decision is not (ProductRequestStatus.Approved or ProductRequestStatus.Rejected) || notes?.Length > 1000) throw Invalid("Choose Approved or Rejected and keep notes under 1000 characters.");
//        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
//        var request = await db.ProductRequests.Include(r => r.ProductRequestImages).SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);
//        if (request is null) throw NotFound();
//        if (request.Status != ProductRequestStatus.Pending) throw new BusinessException(BusinessError.InvalidState, "This request has already been reviewed.", "تمت مراجعة هذا الطلب بالفعل.");
//        request.Status = decision;
//        request.ReviewedBy = reviewer.Id;
//        request.ReviewedAt = DateTime.UtcNow;
//        request.ReviewNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
//        await db.SaveChangesAsync(cancellationToken);
//        await tx.CommitAsync(cancellationToken);
//        return new ProductRequestDto(request.Id, request.OrderId, request.Description, request.Status, request.ReviewedBy, request.ReviewedAt, request.ReviewNotes, request.CreatedAt,
//            request.ProductRequestImages.Select(i => new ImageDto(i.Id, i.ObjectKey.EndsWith(".png", StringComparison.Ordinal) ? "image.png" : "image.jpg")).ToList());
//    }

//    private async Task<ProductRequestDto> ProjectAsync(long id, IReadOnlyList<ImageDto>? uploaded, CancellationToken ct)
//    {
//        var request = await db.ProductRequests.AsNoTracking().Include(r => r.ProductRequestImages).SingleAsync(r => r.Id == id, ct);
//        var list = uploaded?.Count > 0 ? uploaded : request.ProductRequestImages.Select(i => new ImageDto(i.Id, i.ObjectKey.EndsWith(".png", StringComparison.Ordinal) ? "image.png" : "image.jpg")).ToList();
//        return new ProductRequestDto(request.Id, request.OrderId, request.Description, request.Status, request.ReviewedBy, request.ReviewedAt, request.ReviewNotes, request.CreatedAt, list);
//    }

//    private static ProductRequestDto ToDto(ProductRequest request) => new(request.Id, request.OrderId, request.Description, request.Status, request.ReviewedBy, request.ReviewedAt, request.ReviewNotes, request.CreatedAt,
//        request.ProductRequestImages.Select(i => new ImageDto(i.Id, i.ObjectKey.EndsWith(".png", StringComparison.Ordinal) ? "image.png" : "image.jpg")).ToList());

//    private async Task<ApplicationUser> RequireAsync(ActorDto actor, string[] allowed, CancellationToken ct)
//    {
//        ct.ThrowIfCancellationRequested();
//        if (actor.UserId == Guid.Empty || !allowed.Contains(actor.Role, StringComparer.Ordinal)) throw Forbidden();
//        var user = await users.FindByIdAsync(actor.UserId.ToString());
//        if (user is null || !user.IsActive) throw Forbidden();
//        var roles = await users.GetRolesAsync(user);
//        if (roles.Count != 1 || roles[0] != actor.Role) throw Forbidden();
//        return user;
//    }
//    private static BusinessException Invalid(string text, string? field = null) => new(BusinessError.Validation, text, "تعذر تنفيذ الطلب. تحقق من البيانات.", field);
//    private static BusinessException Forbidden() => new(BusinessError.Forbidden, "This operation is not permitted.", "غير مصرح بهذا الإجراء.");
//    private static BusinessException NotFound() => new(BusinessError.NotFound, "The product request was not found.", "طلب المنتج غير موجود.");
//}