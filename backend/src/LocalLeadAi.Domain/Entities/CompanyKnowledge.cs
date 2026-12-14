namespace LocalLeadAi.Domain.Entities;

public class CompanyKnowledge : BaseEntity
{
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;
    public string Title { get; set; } = "";
    public string Category { get; set; } = "services";
    public string Content { get; set; } = "";
    public string? SourceUrl { get; set; }
    public string Status { get; set; } = "Draft";
    public int Version { get; set; } = 1;
    public Guid CreatedById { get; set; }
    public Guid? ApprovedById { get; set; }
    public DateTime? ApprovedAt { get; set; }
}

public class KnowledgeRevision : BaseEntity
{
    public Guid KnowledgeId { get; set; }
    public int Version { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string Status { get; set; } = "";
    public Guid ActorId { get; set; }
}
