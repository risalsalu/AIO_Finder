using System;

namespace LocalLeadAi.Domain.Entities;

public class LeadTimeline : BaseEntity
{
    public Guid LeadId { get; set; }
    public string ActionType { get; set; } = null!; // e.g. "StatusChanged", "NoteAdded", "EmailSent", "ReminderSet"
    public string Details { get; set; } = null!;
    public Guid? PerformedByUserId { get; set; }

    public Lead Lead { get; set; } = null!;
    public User? PerformedByUser { get; set; }
}
