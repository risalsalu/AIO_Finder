using System.Text.Json;
using System.Text.RegularExpressions;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Api.Services;

public record ListingSource(string Provider, string Url, DateTime? ObservedAt, bool FromCache);
public record DiscoveryBusiness(Guid Id, string Name, string? Category, string? City, string? Address,
    string? Phone, string? Email, string? Website, double? Distance);
public record RankedListing(DiscoveryBusiness Business, ListingSource Source, ServiceOpportunity[] Opportunities,
    ServiceOpportunity Recommended, Guid? ExistingLeadId, bool HasContact);
public record DiscoverySnapshot(RankedListing[] Items);
public record DiscoveryImportEvidence(string Service, int Score, string Confidence, string[] Evidence,
    string Provider, string SourceUrl, DateTime? ObservedAt, bool FromCache, string ScoringVersion);

public static class DiscoveryRanking
{
    public const string Version = "rules-v2";
    public const string EventType = "DiscoveryImportedV1";
    public static bool ValidService(string? service) => service is null or "Any" || ProspectsController.Services.Contains(service);

    public static ListingSource? Source(Business b, DateTime? observedAt = null, bool cached = true)
    {
        if (b.IsDemo || string.IsNullOrWhiteSpace(b.Name)) return null;
        var match = Regex.Match(b.GooglePlaceId ?? "", @"^osm-(node|way|relation)-([1-9][0-9]*)$");
        if (match.Success) return new("OpenStreetMap", $"https://www.openstreetmap.org/{match.Groups[1].Value}/{match.Groups[2].Value}", observedAt, cached);
        var id = b.GooglePlaceId;
        if (!string.IsNullOrWhiteSpace(id) && !id.StartsWith("mock", StringComparison.OrdinalIgnoreCase) &&
            b.GoogleMapsUrl == "https://www.google.com/maps/place/?q=place_id:" + id)
            return new("Google Places", b.GoogleMapsUrl, observedAt, cached);
        return null; // Unknown, legacy and fixture IDs are not verified provider provenance.
    }

    public static bool HasContact(Business b) => (b.Phone?.Count(char.IsDigit) >= 7) ||
        (!string.IsNullOrWhiteSpace(b.Email) && System.Net.Mail.MailAddress.TryCreate(b.Email, out _));

    public static bool IsDailyWebsiteCandidate(Business b) => Source(b) != null && HasContact(b) &&
        !string.IsNullOrWhiteSpace(b.Category) && !string.IsNullOrWhiteSpace(b.City) &&
        (string.IsNullOrWhiteSpace(b.Website) || b.WebsiteAnalysis is { } a &&
            a.AnalyzedAt >= DateTime.UtcNow.AddDays(-30) &&
            (!a.HasHttps || string.IsNullOrWhiteSpace(a.SeoTitle) && string.IsNullOrWhiteSpace(a.SeoDescription)));

    public static string DailyService(Business b) => string.IsNullOrWhiteSpace(b.Website) ? "Website" : "WebsiteRedesign";

    public static RankedListing? Rank(Business business, Lead? visibleLead, string? service, ListingSource? source = null, double? distance = null)
    {
        source ??= Source(business);
        if (source == null) return null;
        var lead = visibleLead ?? new Lead { Business = business };
        lead.Business = business;
        var scores = ProspectsController.Score(lead);
        var recommended = (service is null or "Any" ? scores : scores.Where(s => s.Service == service))
            .OrderByDescending(s => s.Score).First();
        return new(new(business.Id, business.Name, business.Category, business.City, business.Address,
            business.Phone?.Count(char.IsDigit) >= 7 ? business.Phone : null, business.Email, business.Website, distance),
            source, scores, recommended, visibleLead?.Id, HasContact(business));
    }

    public static DiscoveryImportEvidence? Read(LeadTimeline timeline)
    {
        if (timeline.ActionType != EventType) return null;
        try { return JsonSerializer.Deserialize<DiscoveryImportEvidence>(timeline.Details); }
        catch (JsonException) { return null; }
    }
}
