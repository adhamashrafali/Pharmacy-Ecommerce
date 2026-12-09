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

    /// <summary>Admin/Pharmacist lookup of one Driver account (active or not) for assignment checks and display. Null when the id is not a Driver.</summary>
    Task<UserDto?> FindDriverAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default);
}


//using Pharmacy.BLL.DTOs;
//namespace Pharmacy.BLL.Interfaces;

//public interface IUserService
//{
//    Task<PageDto<UserDto>> SearchAsync(ActorDto actor, UserFilterDto filter, CancellationToken cancellationToken = default);
//    Task<UserDetailsDto> GetAsync(ActorDto actor, Guid id, CancellationToken cancellationToken = default);
//    Task<UserDto> CreateStaffAsync(ActorDto actor, CreateStaffDto input, CancellationToken cancellationToken = default);
//    Task<UserDto> UpdateAsync(ActorDto actor, Guid id, UpdateUserDto input, CancellationToken cancellationToken = default);
//    Task SetActiveAsync(ActorDto actor, Guid id, bool active, CancellationToken cancellationToken = default);
//    Task<IReadOnlyList<UserDto>> ActiveDriversAsync(ActorDto actor, string? search = null, CancellationToken cancellationToken = default);
//}
