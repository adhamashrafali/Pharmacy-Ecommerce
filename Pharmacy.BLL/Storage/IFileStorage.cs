namespace Pharmacy.BLL.Storage;

public interface IFileStorage
{
    Task<string> SaveAsync(string folder, string fileName, string contentType, byte[] content, CancellationToken cancellationToken = default);
    Task<(byte[] Content, string ContentType)> ReadAsync(string objectKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default);
}
