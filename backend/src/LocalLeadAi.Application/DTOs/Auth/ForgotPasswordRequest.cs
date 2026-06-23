using System.ComponentModel.DataAnnotations;

namespace LocalLeadAi.Application.DTOs.Auth;

public class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = null!;
}
