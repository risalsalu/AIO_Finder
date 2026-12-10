using System;

namespace LocalLeadAi.Domain.Entities;

public class SearchHistory : BaseEntity
{
    public string Category { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double Radius { get; set; }
    public int ResultsCount { get; set; }
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;

    public Guid? UserId { get; set; }
    public User? User { get; set; }
}
