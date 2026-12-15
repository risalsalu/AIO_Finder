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
        if (!b.IsDemo && !string.IsNullOrWhiteSpace(b.Name) && !BusinessQuality.PermanentlyClosed(b.BusinessStatus) && b.GooglePlaceId?.StartsWith("public:") == true && Uri.TryCreate(b.GooglePlaceId[7..], UriKind.Absolute, out var publicUrl) && publicUrl.Scheme is "https" or "http" && string.IsNullOrEmpty(publicUrl.UserInfo))
            return new("Public business listing", publicUrl.AbsoluteUri, observedAt, cached);
        if (b.IsDemo || string.IsNullOrWhiteSpace(b.Name) || BusinessQuality.PermanentlyClosed(b.BusinessStatus)) return null;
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

    public static string? DailyWebsiteFit(Business b)
    {
        // Use provider category fields, not a business name or the requested search keyword.
        var category = Regex.Replace($"{b.Category} {b.Subcategory}".ToLowerInvariant(), @"[_-]+", " ");
        bool Fits(string pattern) => Regex.IsMatch(category, @"\b(?:" + pattern + @")\b");
        if (Fits(@"clinic|clinics|doctor|doctors|dentist|dentists|dental|dentistry|hospital|hospitals|medical centre|medical center|healthcare"))
            return "Clinic or dental practice: service information and appointment enquiries.";
        if (Fits(@"builder|builders|building contractor|construction company|construction|architect|architects|architecture|interior designer|interior design|interior decoration|interior decorator"))
            return "Building or design service: project portfolio and quotation enquiries.";
        if (Fits(@"hotel|hotels|resort|resorts|homestay|homestays|guest house|guest houses|chalet|hostel|lodging"))
            return "Accommodation: room information and direct booking enquiries.";
        if (Fits(@"coaching|training|tutoring|tuition|educational consultant"))
            return "Coaching or training service: course information and admission enquiries.";
        if (Fits(@"wedding|wedding planner|wedding services|event management|event planner|event planning|events|photographer|photography"))
            return "Wedding or event service: portfolio, packages and availability enquiries.";
        if (Fits(@"home services|plumber|plumbing|electrician|electrical|hvac|air conditioning|pest control|cleaning|cleaning services|building maintenance"))
            return "Home service: service areas and booking or quotation enquiries.";
        if (Fits(@"manufacturer|manufacturers|manufacturing|wholesale|wholesaler|wholesalers|trade"))
            return "Manufacturer or wholesaler: product catalogue and quotation enquiries.";
        if (Fits(@"furniture|modular kitchen|solar|waterproofing|roofing|fabrication|aluminium|upvc|glass|landscaping|garden|cctv|security|fire safety|water treatment|printing|signage|car detailing|car wash|car repair|auto repair|garage|equipment rental|tool rental|laundry|moving|movers|tailor|tailoring|boutique|cake|pet boarding|pet grooming|surveying|specialist services"))
            return "Specialist business: portfolio, service or product details and quotation enquiries; owner need remains unconfirmed.";
        return null;
    }

    public static bool IsDailyWebsiteCandidate(Business b) => Source(b) != null && HasContact(b) && DailyWebsiteFit(b) != null &&
        !string.IsNullOrWhiteSpace(b.Category) && !string.IsNullOrWhiteSpace(b.City) &&
        (string.IsNullOrWhiteSpace(b.Website) || b.WebsiteAnalysis is { } a &&
            a.AnalyzedAt >= DateTime.UtcNow.AddDays(-30) &&
            (!a.HasHttps || string.IsNullOrWhiteSpace(a.SeoTitle) && string.IsNullOrWhiteSpace(a.SeoDescription)));

    public static string DailyService(Business b) => string.IsNullOrWhiteSpace(b.Website) ? "Website" : "WebsiteRedesign";

    public static RankedListing? RankDaily(Business business, Lead? visibleLead = null)
    {
        if (!IsDailyWebsiteCandidate(business)) return null;
        var ranked = Rank(business, visibleLead, DailyService(business));
        if (ranked == null) return null;
        var recommended = ranked.Recommended with
        {
            Evidence = [.. ranked.Recommended.Evidence, DailyWebsiteFit(business)!, "Category fit is a prospecting signal; confirm the owner's website need."]
        };
        return ranked with
        {
            Recommended = recommended,
            Opportunities = ranked.Opportunities.Select(o => o.Service == recommended.Service ? recommended : o).ToArray()
        };
    }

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
