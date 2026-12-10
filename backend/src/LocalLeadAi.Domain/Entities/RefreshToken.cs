using System;
using System.Text.Json.Serialization;

namespace LocalLeadAi.Domain.Entities;

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    [JsonIgnore]
    public string Token { get; set; } = null!;
    public DateTime ExpiresAt { get; set; }
    public bool IsRevoked { get; set; }
    
    [JsonIgnore]
    public User User { get; set; } = null!;
    
    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsActive => !IsRevoked && !IsExpired;
}
