namespace Pharmacy.Web.Services;

// Development-only identifiers and bytes. Replace with storage + DAL long image keys in the BLL.
public static class DevelopmentUiImages
{
    private static long nextId;
    public static long NextId() => Interlocked.Increment(ref nextId);
    public static async Task<Pharmacy.Web.Models.UploadPreviewVm?> Read(IFormFile file)
    {
        if(file.Length is <= 0 or > 5*1024*1024 || file.ContentType is not ("image/png" or "image/jpeg"))return null;
        using var buffer=new MemoryStream();await file.CopyToAsync(buffer);var bytes=buffer.ToArray();
        var valid=file.ContentType=="image/png"?bytes.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}):bytes.AsSpan().StartsWith(new byte[]{255,216,255});
        return valid?new(){Name=Path.GetFileName(file.FileName),ContentType=file.ContentType,Bytes=bytes}:null;
    }
    public static void Assign(Pharmacy.Web.Models.UploadPreviewVm image,string kind)
    {image.Id=NextId();image.ObjectKey=$"demo/{kind}/{image.Id}";}
}
