using System.Collections.Generic;
using System.Text.Json.Serialization;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Domain.Entities;

public class User : BaseEntity
{
    public string Email { get; set; } = null!;
    [JsonIgnore]
    public string PasswordHash { get; set; } = null!;
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public UserRole Role { get; set; } = UserRole.User;
    /// <summary>
    /// Null for Main Admin (can access both companies); otherwise "neoriz" or "emblingo".
    /// </summary>
    public string? CompanySlug { get; set; }

    [JsonIgnore]
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    [JsonIgnore]
    public ICollection<Lead> AssignedLeads { get; set; } = new List<Lead>();
    [JsonIgnore]
    public ICollection<SearchHistory> SearchHistories { get; set; } = new List<SearchHistory>();
}
