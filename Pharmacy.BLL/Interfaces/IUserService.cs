using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IUserService
{
    Task<PageDto<UserDto>> SearchAsync(ActorDto actor, UserFilterDto filter, CancellationToken cancellationToken = default);
    Task<UserDetailsDto> GetAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default);
    Task<UserDto> CreateStaffAsync(ActorDto actor, CreateStaffDto input, CancellationToken cancellationToken = default);
    Task<UserDto> UpdateAsync(ActorDto actor, Guid id, UpdateUserDto input, CancellationToken cancellationToken = default);
    Task SetActiveAsync(ActorDto actor, Guid id, bool active, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> ActiveDriversAsync(ActorDto actor, string? search = null, CancellationToken cancellationToken = default);
}
