using System;

namespace LocalLeadAi.Domain.Entities;

public class LeadScore
{
    public Guid BusinessId { get; set; }
    public double FinalScore { get; set; }
    public string ScoringDetails { get; set; } = null!; // JSON details of score components
    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;

    public Business Business { get; set; } = null!;
}
