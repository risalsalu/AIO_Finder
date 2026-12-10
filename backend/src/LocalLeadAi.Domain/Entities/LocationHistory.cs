using System;

namespace LocalLeadAi.Domain.Entities;

public class LocationHistory : BaseEntity
{
    public Guid UserId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double Accuracy { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public string CompanySlug { get; set; } = CompanyCatalog.Neoriz;

    public User User { get; set; } = null!;
}
