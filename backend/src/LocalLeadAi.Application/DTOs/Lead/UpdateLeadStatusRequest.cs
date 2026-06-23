using System.ComponentModel.DataAnnotations;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Application.DTOs.Lead;

public class UpdateLeadStatusRequest
{
    [Required]
    public LeadStatus Status { get; set; }
}
