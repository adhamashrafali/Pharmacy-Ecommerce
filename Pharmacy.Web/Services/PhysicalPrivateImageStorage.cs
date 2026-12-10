using System.Text.RegularExpressions;
using Pharmacy.BLL.Interfaces;

namespace Pharmacy.Web.Services;

/// <summary>Stores user uploads outside wwwroot; DB ObjectKey values are opaque generated names.</summary>
public sealed class PhysicalPrivateImageStorage : IPrivateImageStorage
{
    private static readonly Regex KeyPattern = new(@"^[a-f0-9]{32}\.(png|jpg)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly string root;

    public PhysicalPrivateImageStorage(IWebHostEnvironment environment, IConfiguration configuration)
    {
        var configured = configuration["PrivateImageStorage:Root"];
        root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? Path.Combine(environment.ContentRootPath, "App_Data", "PrivateImages") : Path.IsPathRooted(configured) ? configured : Path.Combine(environment.ContentRootPath, configured));
        Directory.CreateDirectory(root);
    }

    public async Task<string> PutAsync(byte[] content, string extension, CancellationToken cancellationToken = default)
    {
        if (content.Length is 0 or > 5 * 1024 * 1024 || extension is not ("png" or "jpg")) throw new InvalidDataException("Invalid image payload.");
        var key = $"{Guid.NewGuid():N}.{extension}";
        var path = Resolve(key);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        try
        {
            await using (stream)
            {
                await stream.WriteAsync(content, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
        }
        catch
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
        return key;
    }

    public async Task<byte[]> ReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length is <= 0 or > 5 * 1024 * 1024) throw new FileNotFoundException("Image object is unavailable.");
        return await File.ReadAllBytesAsync(path, cancellationToken);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Resolve(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string Resolve(string key)
    {
        if (!KeyPattern.IsMatch(key)) throw new InvalidDataException("Invalid image object key.");
        var path = Path.GetFullPath(Path.Combine(root, key));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid image object key.");
        return path;
    }
}