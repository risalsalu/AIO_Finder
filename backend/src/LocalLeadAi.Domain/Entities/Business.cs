using System;

namespace LocalLeadAi.Domain.Entities;

public class Business : BaseEntity
{
    public string? GooglePlaceId { get; set; }
    public string Name { get; set; } = null!;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Website { get; set; }
    public string? Email { get; set; }
    public double Rating { get; set; }
    public int ReviewCount { get; set; }
    public string? OpeningHours { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? GoogleMapsUrl { get; set; }
    public string? Category { get; set; }
    public string? PrimaryPhotoUrl { get; set; }
    public string? SocialLinks { get; set; } // Semicolon or JSON separated links: Twitter;Facebook;Instagram...
    public string? BusinessStatus { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public ContactVerification? ContactVerification { get; set; }
    public string? Street { get; set; }
    public string? Area { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public string? Subcategory { get; set; }
    public string? PriceLevel { get; set; }
    public string? Description { get; set; }
    public string? AccessibilityInfo { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public double Distance { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool IsDemo => DemoBusinesses.IsUnchangedFixture(this);
    
    public WebsiteAnalysis? WebsiteAnalysis { get; set; }
    public LeadScore? LeadScore { get; set; }
}
