namespace Pharmacy.BLL.DTOs;

public sealed record LoginDto(string Email, string Password, bool RememberMe);
public record RegisterCustomerDto(string FirstName, string LastName, string Email, string PhoneNumber, string Password);
public sealed record CreateStaffDto(string FirstName, string LastName, string Email, string PhoneNumber, string Password, string Role);
public sealed record UpdateUserDto(string FirstName, string LastName, string Email, string PhoneNumber);
public sealed record ResetPasswordDto(Guid UserId, string Token, string Password);
public sealed record ChangePasswordDto(string CurrentPassword, string Password);
public sealed record UserDto(Guid Id, string FirstName, string LastName, string Email, string PhoneNumber, string Role, bool IsActive, bool PhoneNumberConfirmed);
public sealed record UserFilterDto(string? Role = null, string? Search = null, bool? IsActive = null, int Page = 1, int PageSize = 20);
public sealed record UserDetailsDto(UserDto User, IReadOnlyList<OrderDto> Orders, IReadOnlyList<AddressDto> Addresses);
