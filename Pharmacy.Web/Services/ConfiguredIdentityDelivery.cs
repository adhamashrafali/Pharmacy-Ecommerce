using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using Pharmacy.BLL.Interfaces;

namespace Pharmacy.Web.Services;

public sealed class ConfiguredIdentityDelivery(IConfiguration configuration, IHttpClientFactory clients) : IIdentityDelivery
{
    public async Task SendPasswordResetAsync(string email, Guid userId, string token, CancellationToken cancellationToken = default)
    {
        var baseUrl = configuration["Identity:PublicBaseUrl"]?.TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("Identity:PublicBaseUrl must be an HTTPS URL.");
        var link = $"{baseUrl}/Auth/ResetPassword?userId={userId:D}&token={Uri.EscapeDataString(token)}";
        var safeLink = WebUtility.HtmlEncode(link);
        await SendEmailAsync(email, "Reset your pharmacy account password", $"<p>Use the link below to reset your password. It expires in five minutes.</p><p><a href=\"{safeLink}\">Reset password</a></p>", cancellationToken);
    }

    public Task SendPhoneCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
    {
        var endpoint = configuration["Identity:Sms:Endpoint"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("Identity:Sms:Endpoint must be an HTTPS URL.");
        return SendSmsRequestAsync(uri, phoneNumber, $"Your pharmacy verification code is {code}. It expires in five minutes.", cancellationToken);
    }

    private async Task SendSmsRequestAsync(Uri endpoint, string phoneNumber, string message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        var apiKey = configuration["Identity:Sms:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new { to = phoneNumber, message }), Encoding.UTF8, MediaTypeNames.Application.Json);
        using var response = await clients.CreateClient(nameof(ConfiguredIdentityDelivery)).SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task SendEmailAsync(string recipient, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var section = configuration.GetSection("Identity:Smtp");
        var host = section["Host"];
        var from = section["From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)) throw new InvalidOperationException("SMTP delivery is not configured.");
        var port = int.TryParse(section["Port"], out var parsedPort) ? parsedPort : 587;
        using var message = new MailMessage(from, recipient, subject, htmlBody) { IsBodyHtml = true };
        using var client = new SmtpClient(host, port) { EnableSsl = !bool.TryParse(section["UseSsl"], out var ssl) || ssl, DeliveryMethod = SmtpDeliveryMethod.Network };
        var username = section["Username"];
        var password = section["Password"];
        if (!string.IsNullOrWhiteSpace(username)) client.Credentials = new NetworkCredential(username, password);
        await client.SendMailAsync(message, cancellationToken);
    }
}