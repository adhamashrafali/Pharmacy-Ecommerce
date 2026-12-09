using Pharmacy.BLL.DTOs;
namespace Pharmacy.BLL.Interfaces;

public interface IAuthenticationService
{
    Task<UserDto> SignInAsync(LoginDto input, CancellationToken cancellationToken = default);
    Task<Guid> RegisterCustomerAsync(RegisterCustomerDto input, CancellationToken cancellationToken = default);
    Task SignOutAsync(CancellationToken cancellationToken = default);
    Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(ResetPasswordDto input, CancellationToken cancellationToken = default);
    Task ChangePasswordAsync(ActorDto actor, ChangePasswordDto input, CancellationToken cancellationToken = default);
    Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default);

    /// <summary>Verified-phone status, used by checkout, prescription and product-request submission.</summary>
    Task<bool> IsPhoneVerifiedAsync(ActorDto actor, CancellationToken cancellationToken = default);
    Task<bool> ValidateSessionAsync(System.Security.Claims.ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}



//using Pharmacy.BLL.DTOs;
//namespace Pharmacy.BLL.Interfaces;

//public interface IAuthenticationService
//{
//    Task<UserDto> SignInAsync(LoginDto input, CancellationToken cancellationToken = default);
//    Task<Guid> RegisterCustomerAsync(RegisterCustomerDto input, CancellationToken cancellationToken = default);
//    Task SignOutAsync(CancellationToken cancellationToken = default);
//    Task SendPasswordResetAsync(string email, CancellationToken cancellationToken = default);
//    Task ResetPasswordAsync(ResetPasswordDto input, CancellationToken cancellationToken = default);
//    Task ChangePasswordAsync(ActorDto actor, ChangePasswordDto input, CancellationToken cancellationToken = default);
//    Task SendPhoneCodeAsync(ActorDto actor, CancellationToken cancellationToken = default);
//    Task VerifyPhoneAsync(ActorDto actor, string code, CancellationToken cancellationToken = default);
//    Task<bool> ValidateSessionAsync(System.Security.Claims.ClaimsPrincipal principal, CancellationToken cancellationToken = default);
//}
