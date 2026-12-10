using Pharmacy.BLL.Interfaces;
using Pharmacy.BLL.Storage;

namespace Pharmacy.Web.Services;

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _root;
    private readonly IPrivateImageStorage _privateImages;

    public LocalFileStorage(IWebHostEnvironment env, IPrivateImageStorage privateImages)
    {
        _privateImages = privateImages;
        _root = Path.Combine(env.ContentRootPath, "App_Data", "uploads");
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(string folder, string fileName, string contentType, byte[] content, CancellationToken cancellationToken = default)
    {
        var safeFolder = SanitizeSegment(folder);
        var ext = contentType.Equals("image/png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
        var key = $"{safeFolder}/{DateTime.UtcNow:yyyyMM}/{Guid.NewGuid():N}{ext}";
        var full = FullPath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, content, cancellationToken);
        return key;
    }

    public async Task<(byte[] Content, string ContentType)> ReadAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var full = FullPath(objectKey);
        if (!File.Exists(full)) throw new FileNotFoundException("File not found.");
        var bytes = await File.ReadAllBytesAsync(full, cancellationToken);
        var ext = Path.GetExtension(full).ToLowerInvariant();
        var type = ext == ".png" ? "image/png" : "image/jpeg";
        return (bytes, type);
    }

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        if (!objectKey.Contains('/')) return _privateImages.DeleteAsync(objectKey, cancellationToken);

        var full = FullPath(objectKey);
        if (File.Exists(full)) File.Delete(full);
        return Task.CompletedTask;
    }

    private string FullPath(string objectKey)
    {
        var normalized = (objectKey ?? string.Empty).Replace('\\', '/').TrimStart('/');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Contains("..", StringComparison.Ordinal) || normalized.Contains(':'))
            throw new InvalidOperationException("Invalid storage key.");
        var full = Path.GetFullPath(Path.Combine(_root, normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootFull = Path.GetFullPath(_root + Path.DirectorySeparatorChar);
        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid storage key.");
        return full;
    }

    private static string SanitizeSegment(string value)
    {
        var cleaned = new string((value ?? "misc").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return string.IsNullOrWhiteSpace(cleaned) ? "misc" : cleaned;
    }
}
