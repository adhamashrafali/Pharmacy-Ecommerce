namespace Pharmacy.BLL.DTOs;

// Construct actor from authenticated claims only; services must verify active account and role.
public sealed record ActorDto(Guid UserId, string Role);
public sealed record PageRequest(int Page = 1, int PageSize = 20);
public sealed record PageDto<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
public sealed record ImageDto(long Id, string DisplayName);
// Transport bytes only. Storage keys and Identity secrets are never public response properties.
public sealed record UploadDto(string FileName, string ContentType, byte[] Content);
public sealed record ImageContentDto(byte[] Content, string ContentType);
