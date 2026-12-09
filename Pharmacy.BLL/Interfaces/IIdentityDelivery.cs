namespace Pharmacy.BLL.Interfaces;

public interface IIdentityDelivery
{
    Task SendPasswordResetAsync(string email, Guid userId, string token, CancellationToken cancellationToken = default);
    Task SendPhoneCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken = default);
}