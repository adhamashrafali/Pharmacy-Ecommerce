namespace Pharmacy.BLL.Interfaces;

public interface IPrivateImageStorage
{
    Task<string> PutAsync(byte[] content, string extension, CancellationToken cancellationToken = default);
    Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken = default);
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}