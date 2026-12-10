using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Hangfire;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public record ImportDiscoveryRequest([Required, MinLength(1), MaxLength(20)] Guid[] BusinessIds,
    string Service = "Any", int MinimumScore = 0, Guid? RunId = null);

public partial class SearchController
{
    private IQueryable<Lead> DiscoveryLeads(AppDbContext db) =>
        CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, GetCurrentUserId() ?? Guid.Empty).Include(l => l.Timelines);

    private async Task<RankedListing[]> RankListings(AppDbContext db, IEnumerable<Business> businesses, string? service,
        DateTime? observedAt = null, bool cached = true, bool distances = false)
    {
        var listings = businesses.ToArray();
        var ids = listings.Select(b => b.Id).ToArray();
        var leads = await DiscoveryLeads(db).Where(l => ids.Contains(l.BusinessId)).ToListAsync();
        return listings.Select(b => DiscoveryRanking.Rank(b, leads.FirstOrDefault(l => l.BusinessId == b.Id), service,
                DiscoveryRanking.Source(b, observedAt, cached), distances ? b.Distance : null))
            .OfType<RankedListing>().OrderByDescending(r => r.Recommended.Score)
            .ThenByDescending(r => r.HasContact).ThenBy(r => r.Business.Distance).ThenBy(r => r.Business.Id).ToArray();
    }

    [HttpGet("ranked")]
    [EnableRateLimiting("discovery")]
    public async Task<IActionResult> RankedNearby([FromServices] AppDbContext db, string category,
        double latitude, double longitude, double radius = 5, string service = "Any", bool refresh = false,
        bool contactableOnly = false, int minScore = 0)
    {
        if (!DiscoveryRanking.ValidService(service) || minScore is < 0 or > 100) return BadRequest("Invalid service or minimum score.");
        var response = await SearchNearby(category, latitude, longitude, radius, refresh);
        if (response is not OkObjectResult { Value: IEnumerable<Business> found }) return response;
        var results = found.ToArray();
        // Cached discovery payloads may predate audits. Use current saved facts and only accessible sales evidence.
        var ids = results.Select(b => b.Id).ToArray();
        var saved = await db.Businesses.AsNoTracking().Include(b => b.WebsiteAnalysis).Where(b => ids.Contains(b.Id)).ToListAsync();
        foreach (var b in saved) b.Distance = results.First(r => r.Id == b.Id).Distance;
        var cached = Response.Headers["X-Discovery-Cache"] == "true";
        var observedAt = DateTime.TryParse(Response.Headers["X-Discovery-Observed-At"], null,
            System.Globalization.DateTimeStyles.RoundtripKind, out var observed) ? observed.ToUniversalTime() : (DateTime?)null;
        var ranked = (await RankListings(db, saved, service, observedAt, cached, true))
            .Where(r => r.Recommended.Score >= minScore && (!contactableOnly || r.HasContact)).ToArray();
        var items = ranked.Take(250).ToArray();
        var run = new ApiCache { ExpiresAt = DateTime.UtcNow.AddDays(7) };
        run.CacheKey = $"ranked-discovery:{GetCurrentUserId()}:{run.Id}";
        run.ResponseJson = JsonSerializer.Serialize(new DiscoverySnapshot(items));
        db.ApiCaches.Add(run);
        await db.SaveChangesAsync();
        return Ok(new { runId = run.Id, total = ranked.Length, limited = ranked.Length > items.Length,
            scoringVersion = DiscoveryRanking.Version, fromCache = cached, observedAt, items,
            notice = "Provider listings are real-world records, not confirmation that a business is open or wants to buy. Service fit requires qualification." });
    }

    [HttpGet("library")]
    public async Task<IActionResult> DiscoveryLibrary([FromServices] AppDbContext db, string? search = null,
        string service = "Any", int minScore = 0, bool contactableOnly = false, bool newOnly = false, int page = 1, int pageSize = 24)
    {
        if (!GetCurrentUserId().HasValue) return Unauthorized();
        if (!DiscoveryRanking.ValidService(service) || minScore is < 0 or > 100 || page is < 1 or > 1000000 || pageSize is < 1 or > 50)
            return BadRequest("Invalid discovery filters.");
        var query = db.Businesses.AsNoTracking().Include(b => b.WebsiteAnalysis).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(b => b.Name.ToLower().Contains(term) || (b.Category != null && b.Category.ToLower().Contains(term)) || (b.City != null && b.City.ToLower().Contains(term)));
        }
        var rows = (await RankListings(db, await query.ToListAsync(), service))
            .Where(r => r.Recommended.Score >= minScore && (!contactableOnly || r.HasContact) && (!newOnly || r.ExistingLeadId == null)).ToArray();
        return Ok(new { total = rows.Length, page, pageSize, scoringVersion = DiscoveryRanking.Version,
            items = rows.Skip((page - 1) * pageSize).Take(pageSize), notice = "Saved provider listings; original provider freshness is unknown. Re-run discovery to refresh." });
    }

    [HttpPost("import")]
    public async Task<IActionResult> ImportDiscovery([FromServices] AppDbContext db, [FromServices] IBackgroundJobClient jobs,
        ImportDiscoveryRequest request)
    {
        var owner = GetCurrentUserId();
        if (!owner.HasValue) return Unauthorized();
        request = request with { Service = request.Service ?? "Any" };
        if (request.BusinessIds is not { Length: >= 1 and <= 20 } || !DiscoveryRanking.ValidService(request.Service) || request.MinimumScore is < 0 or > 100)
            return BadRequest("Select 1–20 listings and a supported service/score.");
        var ids = request.BusinessIds.Distinct().ToArray();
        DiscoverySnapshot? snapshot = null;
        if (request.RunId.HasValue)
        {
            var key = $"ranked-discovery:{owner}:{request.RunId}";
            var run = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.RunId && c.CacheKey == key && c.ExpiresAt > DateTime.UtcNow);
            if (run == null) return BadRequest("This discovery result has expired or belongs to another user. Run the search again.");
            snapshot = JsonSerializer.Deserialize<DiscoverySnapshot>(run.ResponseJson);
            if (snapshot == null || ids.Any(id => !snapshot.Items.Any(r => r.Business.Id == id))) return BadRequest("Selection does not belong to this discovery result.");
        }
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var company = CompanyContext.ResolveCompany(User, Request);
        var businesses = await db.Businesses.Include(b => b.WebsiteAnalysis).Where(b => ids.Contains(b.Id)).ToListAsync();
        var existing = await CompanyContext.FilterLeads(db.Leads, User, Request, owner.Value).Where(l => ids.Contains(l.BusinessId)).ToListAsync();
        var imported = new List<object>(); var skipped = new List<object>(); var created = new List<Lead>();
        foreach (var id in ids)
        {
            var b = businesses.FirstOrDefault(b => b.Id == id);
            if (b == null || DiscoveryRanking.Source(b) == null) { skipped.Add(new { businessId = id, reason = "No supported provider provenance" }); continue; }
            var duplicate = existing.FirstOrDefault(l => l.BusinessId == id);
            if (duplicate != null) { skipped.Add(new { businessId = id, leadId = duplicate.Id, reason = "Already in your CRM" }); continue; }
            var row = snapshot?.Items.FirstOrDefault(r => r.Business.Id == id) ?? DiscoveryRanking.Rank(b, null, request.Service)!;
            var opportunity = (request.Service == "Any" ? row.Opportunities : row.Opportunities.Where(o => o.Service == request.Service)).OrderByDescending(o => o.Score).First();
            if (opportunity.Score < request.MinimumScore) { skipped.Add(new { businessId = id, reason = "Below selected score" }); continue; }
            var evidence = new DiscoveryImportEvidence(opportunity.Service, opportunity.Score, opportunity.Confidence,
                opportunity.Evidence.Take(3).Select(e => e.Length > 150 ? e[..150] : e).ToArray(), row.Source.Provider,
                row.Source.Url, row.Source.ObservedAt, row.Source.FromCache, DiscoveryRanking.Version);
            var details = JsonSerializer.Serialize(evidence, new JsonSerializerOptions { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) });
            // Keep within the existing timeline column; source and score survive even unusually long audit text.
            if (details.Length > 1000) details = JsonSerializer.Serialize(evidence with { Evidence = ["Review saved business facts and audit to qualify this service."] });
            if (details.Length > 1000) { skipped.Add(new { businessId = id, reason = "Provider reference is too long" }); continue; }
            var lead = new Lead { BusinessId = id, AssignedUserId = owner, CompanySlug = company, Tags = $"discovery;service:{opportunity.Service}" };
            lead.Timelines.Add(new LeadTimeline { LeadId = lead.Id, ActionType = DiscoveryRanking.EventType, Details = details, PerformedByUserId = owner });
            db.Leads.Add(lead); created.Add(lead);
            imported.Add(new { businessId = id, leadId = lead.Id, service = opportunity.Service, opportunity.Score });
        }
        try
        {
            await db.SaveChangesAsync();
            if (transaction != null) await transaction.CommitAsync();
        }
        catch (DbUpdateException) { return Conflict(new { message = "Import conflicted with another update. Refresh the results and retry." }); }
        catch (System.Data.Common.DbException) { return Conflict(new { message = "Import could not be confirmed. Refresh the results before retrying." }); }
        var auditsQueued = 0;
        foreach (var lead in created)
        {
            // Import remains successful if the job store is briefly unavailable; the UI exposes re-audit.
            try { jobs.Enqueue<IWebsiteAnalysisService>(s => s.AnalyzeWebsiteAsync(lead.BusinessId)); auditsQueued++; }
            catch { /* Preserve the committed lead and evidence. */ }
        }
        return Ok(new { imported, skipped, auditsQueued, outreachSent = false });
    }
}
