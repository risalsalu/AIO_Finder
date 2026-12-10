using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LocalLeadAi.Api.Services;

namespace LocalLeadAi.Api.Controllers;

public record SalesObservation(
    [Required] string Service,
    [Required] string Outcome,
    [Required, StringLength(400, MinimumLength = 5)] string Evidence,
    [StringLength(400)] string? SourceUrl = null,
    double[]? Features = null,
    string? ScoringVersion = null);
public record ServiceOpportunity(string Service, int Score, string Confidence, string[] Evidence, string NextQuestion);

// Versioned, append-only records use the existing durable CRM timeline. No schema migration.
[Authorize]
[ApiController]
[Route("api/prospects")]
public class ProspectsController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Services = ["Website", "WebsiteRedesign", "WhatsAppAutomation", "RestaurantPOS", "CustomSoftware", "MobileApp"];
    public static readonly string[] Outcomes = ["NeedConfirmed", "NoNeed", "Contacted", "NoResponse", "Qualified", "DemoBooked", "ProposalSent", "Won", "Lost"];
    public const string EventType = "SalesObservationV1";
    // Only observable pre-outcome inputs. Never include the outcome itself or notes.
    public static double[] Features(Lead lead) => [
        string.IsNullOrWhiteSpace(lead.Business.Website) ? 0 : 1,
        lead.Business.WebsiteAnalysis is { } a && a.AnalyzedAt >= DateTime.UtcNow.AddDays(-90) ? 1 : 0,
        string.IsNullOrWhiteSpace(lead.Business.WebsiteAnalysis?.WhatsAppNumber) ? 0 : 1,
        new[] { "restaurant", "cafe", "café", "bakery", "fast_food" }.Any(c => (lead.Business.Category ?? "").Contains(c, StringComparison.OrdinalIgnoreCase)) ? 1 : 0
    ];
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private IQueryable<Lead> Visible() => db.Leads.Where(l => User.IsInRole("Admin") || l.AssignedUserId == UserId);

    public static SalesObservation? Read(LeadTimeline timeline)
    {
        if (timeline.ActionType != EventType) return null;
        try { return JsonSerializer.Deserialize<SalesObservation>(timeline.Details); }
        catch (JsonException) { return null; }
    }

    public static ServiceOpportunity[] Score(Lead lead)
    {
        var b = lead.Business;
        var audit = b.WebsiteAnalysis;
        var fresh = audit != null && audit.AnalyzedAt >= DateTime.UtcNow.AddDays(-90);
        var restaurant = new[] { "restaurant", "cafe", "café", "bakery", "fast_food" }.Any(c => (b.Category ?? "").Contains(c, StringComparison.OrdinalIgnoreCase));
        var category = $"{b.Category} {b.Subcategory}".ToLowerInvariant();
        bool Fits(params string[] terms) => terms.Any(category.Contains);
        return Services.Select(service =>
        {
            var evidence = new List<string>();
            int score = 15;
            string confidence = "Low";
            if (service == "Website" && string.IsNullOrWhiteSpace(b.Website))
            { score = 45; evidence.Add("No website recorded; absence is not confirmed."); }
            if (service == "WebsiteRedesign" && !string.IsNullOrWhiteSpace(b.Website) && fresh)
            {
                // Use concrete audit observations, never synthetic speed/quality scores.
                if (!audit!.HasHttps) { score += 20; evidence.Add("Saved audit did not detect HTTPS."); }
                if (string.IsNullOrWhiteSpace(audit.SeoTitle)) { score += 10; evidence.Add("Saved audit did not detect a page title."); }
                if (string.IsNullOrWhiteSpace(audit.SeoDescription)) { score += 10; evidence.Add("Saved audit did not detect a meta description."); }
                confidence = evidence.Count > 0 ? "Medium" : "Low";
            }
            if (service == "WhatsAppAutomation" && fresh && !string.IsNullOrWhiteSpace(audit!.WhatsAppNumber))
            { score = 40; evidence.Add("Saved audit detected a WhatsApp contact; automation need is unconfirmed."); }
            if (service == "RestaurantPOS" && restaurant)
            { score = 40; evidence.Add("Business category fits food service; existing POS is unknown."); }
            if (service == "WhatsAppAutomation" && score == 15 && Fits("clinic", "doctor", "dent", "salon", "hairdresser", "beauty", "coaching", "training", "tutoring", "hotel", "retail", "travel", "restaurant"))
            { score = 30; evidence.Add("Category may involve bookings or repeated enquiries; manual workload and consent are unconfirmed."); }
            if (service == "CustomSoftware" && Fits("logistic", "distribut", "wholesale", "warehouse", "manufactur", "agency"))
            { score = 35; evidence.Add("Category may involve operational workflows; current tools and pain points are unknown."); }
            if (service == "MobileApp" && Fits("delivery", "fitness", "gym", "membership", "subscription"))
            { score = 30; evidence.Add("Category may have repeat customer activity; demand for a dedicated app is unconfirmed."); }
            var latest = lead.Timelines.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
                .Select(Read).FirstOrDefault(o => o?.Service == service && o.Outcome is "NeedConfirmed" or "NoNeed" or "Qualified" or "Won" or "Lost");
            if (latest != null)
            {
                score = latest.Outcome switch { "NeedConfirmed" => 80, "Qualified" => 90, _ => 0 };
                confidence = "High";
                evidence.Add($"Team recorded {latest.Outcome}: {latest.Evidence}");
            }
            if (b.IsDemo) { score = 0; confidence = "Low"; evidence.Add("Demo fixture; excluded from best prospects."); }
            if (fresh && service == "WebsiteRedesign") evidence.Add($"Audit source: {b.Website}; inspected {audit!.AnalyzedAt:yyyy-MM-dd} UTC. These are saved audit observations, not rendered usability tests.");
            if (audit != null && !fresh) evidence.Add("Website audit is older than 90 days; refresh before relying on it.");
            if (evidence.Count == 0) evidence.Add("Insufficient evidence; qualification required.");
            var question = service switch
            {
                "Website" => "Do you have a current website, and how do customers enquire?",
                "WebsiteRedesign" => "What problems do customers encounter on your current website?",
                "WhatsAppAutomation" => "Which repeated enquiries or follow-ups take staff time?",
                "RestaurantPOS" => "Which POS do you use, and what billing, kitchen or inventory problems remain?",
                "MobileApp" => "Which recurring customer task would justify installing an app?",
                _ => "Which manual workflow costs your team the most time?"
            };
            return new ServiceOpportunity(service, score, confidence, evidence.ToArray(), question);
        }).ToArray();
    }

    [HttpGet]
    public async Task<IActionResult> List(string? service = null, string? search = null, string? confidence = null,
        int minScore = 0, bool bestOnly = false, bool dueOnly = false, int page = 1, int pageSize = 25)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (page is < 1 or > 1000000 || pageSize is < 1 or > 100 || minScore is < 0 or > 100 ||
            service != null && !Services.Contains(service) || confidence != null && !new[] { "Low", "Medium", "High" }.Contains(confidence))
            return BadRequest("Invalid prospect filters.");
        // Score the complete authorized set before pagination, so older prospects are not hidden.
        var query = Visible().AsNoTracking().Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis).Include(l => l.Timelines).AsSplitQuery();
        var leads = await query.ToListAsync();
        var rows = leads.Select(l => new { Lead = l, Opportunities = Score(l) })
            .Where(x => !bestOnly || !x.Lead.Business.IsDemo && x.Lead.Status != LeadStatus.Won && x.Lead.Status != LeadStatus.Lost)
            .Where(x => !dueOnly || x.Lead.ReminderDate <= DateTime.UtcNow)
            .Where(x => string.IsNullOrWhiteSpace(search) || $"{x.Lead.Business.Name} {x.Lead.Business.Category} {x.Lead.Business.City}".Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(x => new { x.Lead, x.Opportunities, Matches = x.Opportunities.Where(o => (service == null || o.Service == service) && o.Score >= Math.Max(minScore, bestOnly ? 60 : 0) && (confidence == null || o.Confidence == confidence)).ToArray() })
            .Where(x => x.Matches.Length > 0).OrderByDescending(x => x.Matches.Max(o => o.Score)).ThenBy(x => x.Lead.Id).ToArray();
        return Ok(new { total = rows.Length, page, pageSize, scoringVersion = DiscoveryRanking.Version, modelStatus = "Rules only; no trained purchase prediction model",
            items = rows.Skip((page - 1) * pageSize).Take(pageSize).Select(x => new {
                x.Lead.Id, x.Lead.Status, x.Lead.ReminderDate, x.Lead.AssignedUserId,
                business = new { x.Lead.Business.Name, x.Lead.Business.Category, x.Lead.Business.City, x.Lead.Business.IsDemo },
                opportunities = x.Opportunities,
                discoveryEvidence = x.Lead.Timelines.OrderByDescending(t => t.CreatedAt).Select(DiscoveryRanking.Read).FirstOrDefault(e => e != null),
                history = x.Lead.Timelines.Where(t => Read(t) != null).OrderByDescending(t => t.CreatedAt).Select(t => new { t.Id, t.CreatedAt, observation = Read(t) })
            }) });
    }

    [HttpPost("{id:guid}/observations")]
    public async Task<IActionResult> Observe(Guid id, SalesObservation observation)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!Services.Contains(observation.Service) || !Outcomes.Contains(observation.Outcome) ||
            string.IsNullOrWhiteSpace(observation.Evidence) || observation.Evidence.Trim().Length < 5 ||
            observation.SourceUrl != null && (!Uri.TryCreate(observation.SourceUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")))
            return BadRequest("Provide a supported service, outcome, evidence and optional HTTP(S) source URL.");
        var lead = await Visible().Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis).FirstOrDefaultAsync(l => l.Id == id);
        if (lead == null) return NotFound();
        var details = JsonSerializer.Serialize(observation with { Evidence = observation.Evidence.Trim(), Features = Features(lead), ScoringVersion = "features-v1" });
        if (details.Length > 1000) return BadRequest("Evidence and source are too long when encoded; shorten them.");
        db.LeadTimelines.Add(new LeadTimeline { LeadId = id, ActionType = EventType, Details = details, PerformedByUserId = UserId });
        lead.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { message = "Sales observation saved. Pipeline stage is managed separately." });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("training-data")]
    public async Task<IActionResult> TrainingData()
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var timelines = await db.LeadTimelines.AsNoTracking().Include(t => t.Lead).ThenInclude(l => l.Business).Where(t => t.ActionType == EventType).ToListAsync();
        return Ok(timelines.Where(t => !t.Lead.Business.IsDemo).OrderBy(t => t.CreatedAt).Select(t => new { Timeline = t, Observation = Read(t) })
            .Where(x => x.Observation?.ScoringVersion == "features-v1" && x.Observation.Features?.Length == 4)
            .Select(x => new { businessId = x.Timeline.Lead.BusinessId, recordedAt = x.Timeline.CreatedAt,
                service = x.Observation!.Service, outcome = x.Observation.Outcome, features = x.Observation.Features }));
    }
}
