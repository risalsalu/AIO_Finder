namespace LocalLeadAi.Domain.Entities;

public class ReviewDraft : BaseEntity
{
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;
    public Guid? LeadId { get; set; }
    public string Kind { get; set; } = "message";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string SourcesJson { get; set; } = "[]";
    public string? PayloadJson { get; set; }
    public string? LeadFingerprint { get; set; }
    public string Status { get; set; } = "Pending";
    public int Version { get; set; } = 1;
    public Guid CreatedById { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? AppliedAt { get; set; }
}

public class ReviewRevision : BaseEntity
{
    public Guid DraftId { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? PayloadJson { get; set; }
    public Guid ActorId { get; set; }
    public string Action { get; set; } = "";
}

public class SalesInteraction : BaseEntity
{
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;
    public Guid LeadId { get; set; }
    public Guid ReviewDraftId { get; set; }
    public string Channel { get; set; } = "note";
    public string Direction { get; set; } = "inbound";
    public string Body { get; set; } = "";
    public DateTime OccurredAt { get; set; }
    public Guid RecordedById { get; set; }
}
