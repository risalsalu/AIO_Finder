using System;

namespace LocalLeadAi.Domain.Entities;

public class WebsiteAnalysis
{
    public Guid BusinessId { get; set; }
    public bool HasHttps { get; set; }
    public bool HasSsl { get; set; }
    public bool MobileFriendly { get; set; }
    public bool Responsive { get; set; }
    public double? PageSpeedScore { get; set; }
    public string? ContactFormUrl { get; set; }
    public string? DetectedEmail { get; set; }
    public string? WhatsAppNumber { get; set; }
    public string? SocialLinks { get; set; }
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
    public string? FaviconUrl { get; set; }
    public string? DetectedTechStack { get; set; } // e.g. WordPress, React, Shopify
    public double WebsiteQualityScore { get; set; }
    public DateTime AnalyzedAt { get; set; } = DateTime.UtcNow;

    public Business Business { get; set; } = null!;
}
