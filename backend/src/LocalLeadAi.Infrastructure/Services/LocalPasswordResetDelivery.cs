using System.Text.Json;
using LocalLeadAi.Application.Interfaces;
using Microsoft.Extensions.Hosting;

namespace LocalLeadAi.Infrastructure.Services;

// Development-only mailbox. Never expose this directory through HTTP or application logs.
public sealed class LocalPasswordResetDelivery(IHostEnvironment environment) : IPasswordResetDelivery
{
    public bool IsAvailable => environment.IsDevelopment();

    public async Task SendAsync(string email, string token)
    {
        if (!IsAvailable) throw new InvalidOperationException("Password reset delivery is not configured.");
        var directory = Path.Combine(environment.ContentRootPath, ".local-mail");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"{Guid.NewGuid():N}.json"),
            JsonSerializer.Serialize(new { email, token, expiresAt = DateTime.UtcNow.AddMinutes(15) }));
    }
}
