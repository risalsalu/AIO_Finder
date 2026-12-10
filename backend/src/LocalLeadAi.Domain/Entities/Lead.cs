using System;
using System.Collections.Generic;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Domain.Entities;

public class Lead : BaseEntity
{
    public Guid BusinessId { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.New;
    public string? Notes { get; set; }
    public string? Tags { get; set; } // e.g. "seo;email-outreach;call"
    public DateTime? ReminderDate { get; set; }
    public Guid? AssignedUserId { get; set; }
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;

    public Business Business { get; set; } = null!;
    public User? AssignedUser { get; set; }

    public ICollection<LeadTimeline> Timelines { get; set; } = new List<LeadTimeline>();
}
