using System.ComponentModel.DataAnnotations;
using Pharmacy.DAL.Entities;

namespace Pharmacy.Web.Models;

public sealed class LoginVm
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}
public class RegistrationVm
{
    [Required, StringLength(100)] public string FirstName { get; set; } = "";
    [Required, StringLength(100)] public string LastName { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9]{10,15}$")] public string PhoneNumber { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 12), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
public sealed class ForgotPasswordVm
{
    [Required, EmailAddress] public string Email { get; set; } = "";
}
public sealed class ResetPasswordVm
{
    public Guid UserId { get; set; }
    [Required] public string Token { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 12), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
public sealed class ChangePasswordVm
{
    [Required, DataType(DataType.Password)] public string CurrentPassword { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 12), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
}
public sealed class PhoneVerificationVm
{
    [Required, RegularExpression(@"^\d{6}$")] public string Code { get; set; } = "";
    public string? ReturnUrl { get; set; }
}
public sealed class ManualProductRequestVm
{
    [StringLength(1000)] public string? Description { get; set; }
    public List<IFormFile> Images { get; set; } = [];
}
public sealed class StaffCreateVm : RegistrationVm
{
    [Required] public string Role { get; set; } = AppRoles.Pharmacist;
}
public sealed class UserEditVm
{
    public Guid Id { get; set; }
    [Required, StringLength(100)] public string FirstName { get; set; } = "";
    [Required, StringLength(100)] public string LastName { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9]{10,15}$")] public string PhoneNumber { get; set; } = "";
}
// Projections of Identity properties, not separate persisted user entities.
public record UserSummaryVm(Guid Id, string FirstName, string LastName, string Email, string PhoneNumber, string Role, bool IsActive, bool PhoneNumberConfirmed);
public record UserListVm(string Role, IReadOnlyList<UserSummaryVm> Users, string? Search = null, int Page = 1, int TotalPages = 1);
public record UserDetailsVm(UserSummaryVm User, IReadOnlyList<OrderVm> Orders, IReadOnlyList<AddressVm> Addresses);



//using System.ComponentModel.DataAnnotations;
//using Pharmacy.DAL.Entities;

//namespace Pharmacy.Web.Models;

//public sealed class LoginVm
//{
//    [Required, EmailAddress] public string Email { get; set; } = "";
//    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
//    public bool RememberMe { get; set; }
//    public string? ReturnUrl { get; set; }
//}
//public class RegistrationVm
//{
//    [Required, StringLength(100)] public string FirstName { get; set; } = "";
//    [Required, StringLength(100)] public string LastName { get; set; } = "";
//    [Required, EmailAddress] public string Email { get; set; } = "";
//    [Required, RegularExpression(@"^\+?[0-9]{10,15}$")] public string PhoneNumber { get; set; } = "";
//    [Required, StringLength(100, MinimumLength=12), DataType(DataType.Password)] public string Password { get; set; } = "";
//    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
//}
//public sealed class ForgotPasswordVm
//{
//    [Required, EmailAddress] public string Email { get; set; } = "";
//}
//public sealed class ResetPasswordVm
//{
//    public Guid UserId { get; set; }
//    [Required] public string Token { get; set; } = "";
//    [Required, StringLength(100, MinimumLength=12), DataType(DataType.Password)] public string Password { get; set; } = "";
//    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
//}
//public sealed class ChangePasswordVm
//{
//    [Required, DataType(DataType.Password)] public string CurrentPassword { get; set; } = "";
//    [Required, StringLength(100, MinimumLength=12), DataType(DataType.Password)] public string Password { get; set; } = "";
//    [Compare(nameof(Password)), DataType(DataType.Password)] public string ConfirmPassword { get; set; } = "";
//}
//public sealed class PhoneVerificationVm
//{
//    [Required, RegularExpression(@"^\d{6}$")] public string Code { get; set; } = "";
//}
//public sealed class ManualProductRequestVm
//{
//    [StringLength(1000)] public string? Description { get; set; }
//    public List<IFormFile> Images { get; set; } = [];
//}
//public sealed class StaffCreateVm : RegistrationVm
//{
//    [Required] public string Role { get; set; } = AppRoles.Pharmacist;
//}
//public sealed class UserEditVm
//{
//    public Guid Id { get; set; }
//    [Required, StringLength(100)] public string FirstName { get; set; } = "";
//    [Required, StringLength(100)] public string LastName { get; set; } = "";
//    [Required, EmailAddress] public string Email { get; set; } = "";
//    [Required, RegularExpression(@"^\+?[0-9]{10,15}$")] public string PhoneNumber { get; set; } = "";
//}
//// Projections of Identity properties, not separate persisted user entities.
//public record UserSummaryVm(Guid Id, string FirstName, string LastName, string Email, string PhoneNumber, string Role, bool IsActive, bool PhoneNumberConfirmed);
//public record UserListVm(string Role, IReadOnlyList<UserSummaryVm> Users);
//public record UserDetailsVm(UserSummaryVm User, IReadOnlyList<OrderVm> Orders, IReadOnlyList<AddressVm> Addresses);
