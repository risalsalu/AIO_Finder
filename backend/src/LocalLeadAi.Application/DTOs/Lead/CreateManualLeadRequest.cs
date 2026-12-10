using System.ComponentModel.DataAnnotations;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Application.DTOs.Lead;

public class CreateManualLeadRequest
{
    [Required, StringLength(250, MinimumLength = 2)]
    public string Name { get; set; } = null!;

    [StringLength(100)]
    public string? Category { get; set; }

    [StringLength(50)]
    public string? Phone { get; set; }

    [StringLength(150)]
    public string? Email { get; set; }

    [StringLength(500)]
    public string? Website { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(150)]
    public string? City { get; set; }

    public LeadStatus Status { get; set; } = LeadStatus.New;

    [StringLength(2000)]
    public string? Notes { get; set; }

    [StringLength(500)]
    public string? Tags { get; set; }

    public DateTime? ReminderDate { get; set; }
}

public class UpdateLeadDetailsRequest
{
    [Required, StringLength(250, MinimumLength = 2)]
    public string Name { get; set; } = null!;

    [StringLength(100)]
    public string? Category { get; set; }

    [StringLength(50)]
    public string? Phone { get; set; }

    [StringLength(150)]
    public string? Email { get; set; }

    [StringLength(500)]
    public string? Website { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(150)]
    public string? City { get; set; }
}
