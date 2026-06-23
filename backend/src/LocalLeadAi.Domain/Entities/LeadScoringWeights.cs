namespace LocalLeadAi.Domain.Entities;

public class LeadScoringWeights
{
    public double NoWebsiteWeight { get; set; } = 30.0;
    public double NoHttpsWeight { get; set; } = 15.0;
    public double NoResponsiveWeight { get; set; } = 15.0;
    public double MissingContactWeight { get; set; } = 20.0;
    public double NoSocialWeight { get; set; } = 10.0;
    public double LowRatingWeight { get; set; } = 10.0;

    public double Total => NoWebsiteWeight + NoHttpsWeight + NoResponsiveWeight + MissingContactWeight + NoSocialWeight + LowRatingWeight;
}
