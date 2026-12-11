using System.Collections.Concurrent;
using Pharmacy.BLL.Interfaces;

namespace Pharmacy.Web.Services;

/// Development only: nothing is sent. Codes and reset links go to the console log.
public sealed class DevelopmentIdentityDelivery(IHttpContextAccessor accessor, ILogger<DevelopmentIdentityDelivery> logger) : IIdentityDelivery
{
    private readonly ConcurrentDictionary<string, string> sms = new();
    private readonly ConcurrentDictionary<string, string> resetLinks = new(StringComparer.OrdinalIgnoreCase);

    public Task SendPasswordResetAsync(string email, Guid userId, string token, CancellationToken cancellationToken = default)
    {
        var request = accessor.HttpContext?.Request;
        var origin = request is null ? "https://localhost" : $"{request.Scheme}://{request.Host}";
        var link = $"{origin}/Auth/ResetPassword?userId={userId:D}&token={Uri.EscapeDataString(token)}";
        resetLinks[email] = link;
        logger.LogWarning("DEVELOPMENT ONLY - password reset link for {Email}: {Link}", email, link);
        return Task.CompletedTask;
    }

    public Task SendPhoneCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
    {
        var text = $"Your pharmacy verification code is {code}. It expires in five minutes.";
        sms[phoneNumber] = text;
        logger.LogWarning("DEVELOPMENT ONLY - SMS to {Phone}: {Text}", phoneNumber, text);
        return Task.CompletedTask;
    }

    public string? LastSms(string phoneNumber) => sms.TryGetValue(phoneNumber, out var t) ? t : null;
    public string? LastResetLink(string email) => resetLinks.TryGetValue(email, out var l) ? l : null;
}