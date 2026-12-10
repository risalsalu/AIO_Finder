using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace LocalLeadAi.Infrastructure.Data;

/// <summary>
/// Idempotently provisions company-scoped users for Emblingo Technologies and Neoriz Solutions
/// when CompanySeed:EmblingoPassword / CompanySeed:NeorizPassword are provided.
/// </summary>
public static class CompanyUserSeeder
{
    public static async Task EnsureCompanyUsersAsync(
        AppDbContext context,
        IPasswordHasher passwordHasher,
        IConfiguration configuration)
    {
        var emblingoPassword = configuration["CompanySeed:EmblingoPassword"];
        var neorizPassword = configuration["CompanySeed:NeorizPassword"];

        var specs = new List<(string Email, string FirstName, string LastName, string CompanySlug, string? Password)>
        {
            ("rishal@emblingo.com", "Rishal", "Emblingo", CompanyCatalog.Emblingo, emblingoPassword),
            ("mubashir@emblingo.com", "Mubashir", "Emblingo", CompanyCatalog.Emblingo, emblingoPassword),
            ("rizal@emblingo.com", "Rizal", "Emblingo", CompanyCatalog.Emblingo, emblingoPassword),
            ("neon@neorizsolutions.com", "Neon", "Neoriz", CompanyCatalog.Neoriz, neorizPassword),
            ("rizal@neorizsolutions.com", "Rizal", "Neoriz", CompanyCatalog.Neoriz, neorizPassword),
        };

        var changed = false;
        foreach (var (email, firstName, lastName, companySlug, password) in specs)
        {
            if (string.IsNullOrWhiteSpace(password)) continue;
            var normalizedEmail = email.Trim().ToLowerInvariant();
            var existing = await context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);
            if (existing is null)
            {
                context.Users.Add(new User
                {
                    Email = normalizedEmail,
                    FirstName = firstName,
                    LastName = lastName,
                    PasswordHash = passwordHasher.HashPassword(password),
                    Role = UserRole.User,
                    CompanySlug = companySlug,
                    CreatedAt = DateTime.UtcNow,
                });
                changed = true;
            }
            else if (existing.CompanySlug != companySlug)
            {
                existing.CompanySlug = companySlug;
                existing.UpdatedAt = DateTime.UtcNow;
                changed = true;
            }
        }

        if (changed)
        {
            await context.SaveChangesAsync();
        }
    }
}
