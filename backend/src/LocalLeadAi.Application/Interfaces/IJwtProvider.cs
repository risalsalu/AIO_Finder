using System.Security.Claims;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Application.Interfaces;

public interface IJwtProvider
{
    string GenerateToken(User user);
    string GenerateRefreshToken();
    ClaimsPrincipal? GetPrincipalFromExpiredToken(string token);
}
