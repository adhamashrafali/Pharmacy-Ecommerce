using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IImageService
{
    Task<ImageContentDto> ReadProductAsync(ActorDto? actor, long productId, long imageId, CancellationToken cancellationToken = default);
    Task<ImageContentDto> ReadPrescriptionAsync(ActorDto actor, long orderId, long imageId, CancellationToken cancellationToken = default);
    Task<ImageContentDto> ReadRequestAsync(ActorDto actor, long requestId, long imageId, CancellationToken cancellationToken = default);
    Task<ImageDto> ReplaceProductAsync(ActorDto actor, long productId, UploadDto input, CancellationToken cancellationToken = default);
    Task RemoveProductAsync(ActorDto actor, long productId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImageDto>> StoreOrderImagesAsync(ActorDto actor, long orderId, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImageDto>> StoreRequestImagesAsync(ActorDto actor, long requestId, IReadOnlyList<UploadDto> images, CancellationToken cancellationToken = default);

}
