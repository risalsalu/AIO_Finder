using System.Collections.Generic;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Domain.Entities;

public class User : BaseEntity
{
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string FirstName { get; set; } = null!;
    public string LastName { get; set; } = null!;
    public UserRole Role { get; set; } = UserRole.User;
    
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    public ICollection<Lead> AssignedLeads { get; set; } = new List<Lead>();
    public ICollection<SearchHistory> SearchHistories { get; set; } = new List<SearchHistory>();
}
