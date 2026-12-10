using Pharmacy.BLL.DTOs;
using Pharmacy.DAL.Enums;

namespace Pharmacy.BLL.Interfaces;

public interface IProductRequestService
{
    Task<ProductRequestDto> SubmitAsync(ActorDto actor, SubmitManualRequestDto input, CancellationToken cancellationToken = default);
    Task<ProductRequestDto> SubmitForManualOrderAsync(ActorDto actor, long orderId, string description, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default);
    Task<PageDto<ProductRequestDto>> SearchAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<ProductRequestDto> ReviewAsync(ActorDto actor, long requestId, ProductRequestStatus decision, string? notes, CancellationToken cancellationToken = default);

    /// <summary>Admin/Pharmacist queue with owner contact details; pending requests first, then newest.</summary>
    Task<PageDto<StaffProductRequestDto>> QueueAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);

    /// <summary>Admin/Pharmacist detail view of a single request.</summary>
    Task<StaffProductRequestDto> GetForStaffAsync(ActorDto actor, long requestId, CancellationToken cancellationToken = default);
}


//using Pharmacy.BLL.DTOs;
//using Pharmacy.DAL.Enums;

//namespace Pharmacy.BLL.Interfaces;

//public interface IProductRequestService
//{
//    Task<ProductRequestDto> SubmitAsync(ActorDto actor, SubmitManualRequestDto input, CancellationToken cancellationToken = default);
//    Task<ProductRequestDto> SubmitForManualOrderAsync(ActorDto actor, long orderId, string description, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default);
//    Task<PageDto<ProductRequestDto>> SearchAsync(ActorDto actor, ProductRequestStatus? status = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
//    Task<ProductRequestDto> ReviewAsync(ActorDto actor, long requestId, ProductRequestStatus decision, string? notes, CancellationToken cancellationToken = default);
//}