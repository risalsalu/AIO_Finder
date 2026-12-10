using System.Net;
using System.Net.Mail;
using LocalLeadAi.Application.Interfaces;
using Microsoft.Extensions.Configuration;

namespace LocalLeadAi.Infrastructure.Services;

/// <summary>
/// Sends password-reset tokens via SMTP when PasswordReset:Smtp:Host and PasswordReset:Smtp:From are configured.
/// </summary>
public sealed class SmtpPasswordResetDelivery(IConfiguration configuration) : IPasswordResetDelivery
{
    private string? Host => configuration["PasswordReset:Smtp:Host"];
    private string? From => configuration["PasswordReset:Smtp:From"];

    public bool IsAvailable =>
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(From);

    public async Task SendAsync(string email, string token)
    {
        if (!IsAvailable)
            throw new InvalidOperationException("SMTP password reset delivery is not configured.");

        var port = configuration.GetValue<int?>("PasswordReset:Smtp:Port") ?? 587;
        var enableSsl = configuration.GetValue<bool?>("PasswordReset:Smtp:EnableSsl") ?? true;
        var username = configuration["PasswordReset:Smtp:Username"];
        var password = configuration["PasswordReset:Smtp:Password"];
        var resetUrlBase = configuration["PasswordReset:ResetUrlBase"]?.TrimEnd('/');

        var body = string.IsNullOrWhiteSpace(resetUrlBase)
            ? $"Use this single-use token within 15 minutes to reset your AIO Finder password:\n\n{token}"
            : $"Use this single-use link within 15 minutes to reset your AIO Finder password:\n\n{resetUrlBase}?token={Uri.EscapeDataString(token)}\n\nOr enter the token manually: {token}";

        using var message = new MailMessage(From!, email)
        {
            Subject = "AIO Finder password reset",
            Body = body,
            IsBodyHtml = false,
        };

        using var client = new SmtpClient(Host!, port)
        {
            EnableSsl = enableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 15000,
        };

        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password ?? string.Empty);
        }

        await client.SendMailAsync(message);
    }
}
