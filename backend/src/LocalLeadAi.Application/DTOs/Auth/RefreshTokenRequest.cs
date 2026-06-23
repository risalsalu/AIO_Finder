using System.ComponentModel.DataAnnotations;

namespace LocalLeadAi.Application.DTOs.Auth;

public class RefreshTokenRequest
{
    [Required]
    public string AccessToken { get; set; } = null!;

    [Required]
    public string RefreshToken { get; set; } = null!;
}
