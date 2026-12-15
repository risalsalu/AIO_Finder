using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Hangfire;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.DTOs.Discovery;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public record ImportScheduledLeadsRequest(
    [Required, MinLength(1), MaxLength(20)] Guid[] BusinessIds,
    string Service = "Any",
    int MinimumScore = 0);

[Authorize]
[ApiController]
[Route("api/scheduled-leads")]
public class ScheduledLeadsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IScheduledDiscoveryService _scheduledDiscovery;
    private readonly IBackgroundJobClient _jobs;

    public ScheduledLeadsController(
        AppDbContext db,
        IScheduledDiscoveryService scheduledDiscovery,
        IBackgroundJobClient jobs)
    {
        _db = db;
        _scheduledDiscovery = scheduledDiscovery;
        _jobs = jobs;
    }

    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;

    private static DateTime? ComputeNextRunUtc(ScheduledDiscoveryConfig config)
    {
        if (!config.Enabled) return null;
        var tz = ScheduledDiscoveryService.ResolveTimeZone(config.TimeZoneId);
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        var todayTargetLocal = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, config.Hour, config.Minute, 0, DateTimeKind.Unspecified);
        var nextLocal = todayTargetLocal > nowLocal ? todayTargetLocal : todayTargetLocal.AddDays(1);
        return TimeZoneInfo.ConvertTimeToUtc(nextLocal, tz);
    }

    [HttpGet]
    public async Task<IActionResult> List(
        string? region = null,
        string service = "Any",
        int minScore = 0,
        bool contactableOnly = false,
        bool newOnly = false,
        string? search = null,
        Guid? runId = null,
        int page = 1,
        int pageSize = 20)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!DiscoveryRanking.ValidService(service) || minScore is < 0 or > 100 || page is < 1 or > 1000000 || pageSize is < 1 or > 50)
            return BadRequest("Invalid scheduled lead filters.");

        var config = await _scheduledDiscovery.GetConfigAsync();
        var recentRuns = await _scheduledDiscovery.GetRecentRunsAsync(10);

        IReadOnlyList<ScheduledPotentialLeadRecord> records;
        if (runId.HasValue)
        {
            var snapshot = await _scheduledDiscovery.GetRunSnapshotAsync(runId.Value);
            records = snapshot?.Leads ?? [];
        }
        else
        {
            records = await _scheduledDiscovery.GetAllCapturedRecordsAsync();
            records = records.Concat(await DailyQualificationService.CandidatesAsync(_db)).DistinctBy(r => r.BusinessId).ToArray();
        }

        if (!string.IsNullOrWhiteSpace(region) && !region.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedRegion = ScheduledDiscoveryService.NormalizeRegion(region);
            records = records.Where(r => r.Region.Equals(normalizedRegion, StringComparison.OrdinalIgnoreCase)).ToArray();
        }

        var recordMap = records.ToDictionary(r => r.BusinessId);
        var businessIds = recordMap.Keys.ToArray();

        var businesses = businessIds.Length == 0
            ? new List<Business>()
            : await _db.Businesses.AsNoTracking()
                .Include(b => b.WebsiteAnalysis)
                .Where(b => businessIds.Contains(b.Id))
                .ToListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            businesses = businesses.Where(b =>
            {
                recordMap.TryGetValue(b.Id, out var meta);
                return b.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                       (b.Category?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (b.City?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (b.State?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (meta?.HubName.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                       (meta?.State.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
            }).ToList();
        }

        var visibleLeadIds = businessIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await CompanyContext.FilterLeads(_db.Leads.AsNoTracking(), User, Request, UserId)
                .Where(l => businessIds.Contains(l.BusinessId))
                .Select(l => new { l.BusinessId, l.Id })
                .ToListAsync()
                .ContinueWith(t => t.Result.GroupBy(x => x.BusinessId).ToDictionary(g => g.Key, g => g.First().Id));

        var proofs = await DailyQualificationService.ReadAsync(_db, businesses);
        var items = businesses
            .Select(b =>
            {
                visibleLeadIds.TryGetValue(b.Id, out var existingLeadId);
                if (!proofs.TryGetValue(b.Id, out var proof)) return null;
                var dailyService = proof.Service;
                if (service != "Any" && service != dailyService) return null;
                var ranked = DailyQualificationService.Rank(b, proof, existingLeadId == Guid.Empty ? null : new Lead { Id = existingLeadId, Business = b });
                if (ranked == null) return null;
                recordMap.TryGetValue(b.Id, out var meta);
                return new { Ranked = ranked, Meta = meta };
            })
            .Where(x => x != null)
            .Select(x => x!)
            .Where(x => x.Ranked.Recommended.Score >= Math.Max(minScore, config.MinScore))
            .Where(x => !contactableOnly || x.Ranked.HasContact)
            .Where(x => !newOnly || x.Ranked.ExistingLeadId == null)
            .OrderByDescending(x => x.Ranked.Recommended.Score)
            .ThenByDescending(x => x.Meta?.DiscoveredAt ?? DateTime.MinValue)
            .ThenByDescending(x => x.Ranked.HasContact)
            .Take(50)
            .ToArray();

        var paged = items.Skip((page - 1) * pageSize).Take(pageSize).Select(x => new
        {
            x.Ranked.Business,
            x.Ranked.Source,
            x.Ranked.Opportunities,
            x.Ranked.Recommended,
            x.Ranked.ExistingLeadId,
            x.Ranked.HasContact,
            qualification = proofs.GetValueOrDefault(x.Ranked.Business.Id),
            scheduleMeta = x.Meta
        });

        return Ok(new
        {
            total = items.Length,
            page,
            pageSize,
            config,
            nextRunUtc = ComputeNextRunUtc(config),
            latestRun = recentRuns.FirstOrDefault(),
            recentRuns,
            hubCounts = new
            {
                kerala = ScheduledDiscoveryService.KeralaHubs.Length,
                india = ScheduledDiscoveryService.IndiaHubs.Length
            },
            items = paged
        });
    }

    [HttpGet("review")]
    public async Task<IActionResult> ReviewQueue(int page = 1, int pageSize = 20)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (page < 1 || page > 1000000 || pageSize is < 1 or > 50) return BadRequest("Invalid review page.");
        var records = (await DailyQualificationService.CandidatesAsync(_db))
            .Concat(await _scheduledDiscovery.GetAllCapturedRecordsAsync()).DistinctBy(r => r.BusinessId).ToArray();
        var ids = records.Select(r => r.BusinessId).ToArray();
        var businesses = await _db.Businesses.AsNoTracking().Where(b => ids.Contains(b.Id)).ToListAsync();
        var proofs = await DailyQualificationService.ReadAsync(_db, businesses);
        var pending = businesses.Where(DailyQualificationService.DiscoveryCandidate)
            .Where(b => !proofs.TryGetValue(b.Id, out var p) || p.Status == "Review")
            .OrderBy(b => b.Name).ToArray();
        var batchRow = await _db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == DailyQualificationService.BatchKey);
        JsonElement? batch = null;
        try { if (batchRow != null) batch = JsonSerializer.Deserialize<JsonElement>(batchRow.ResponseJson); } catch (JsonException) { }
        return Ok(new { total = pending.Length, page, pageSize, batch,
            excluded = proofs.Values.Count(p => p.Status == "Excluded"),
            items = pending.Skip((page - 1) * pageSize).Take(pageSize).Select(b => new
            {
                business = new DiscoveryBusiness(b.Id, b.Name, b.Category, b.City, b.Address, b.Phone, b.Email, b.Website, null),
                qualification = proofs.GetValueOrDefault(b.Id),
                status = proofs.ContainsKey(b.Id) ? "Review" : "Queued"
            }) });
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("verify")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("discovery")]
    public IActionResult VerifyCurrent()
    {
        var jobId = _jobs.Enqueue<DailyQualificationService>(s => s.VerifyCurrentAsync(true));
        return Accepted(new { jobId, message = "Business, website and contact checks queued. Uncertain leads stay out of the shortlist." });
    }

    [HttpGet("config")]
    public async Task<IActionResult> GetConfig()
    {
        var config = await _scheduledDiscovery.GetConfigAsync();
        return Ok(new
        {
            config,
            nextRunUtc = ComputeNextRunUtc(config),
            hubCounts = new
            {
                kerala = ScheduledDiscoveryService.KeralaHubs.Length,
                india = ScheduledDiscoveryService.IndiaHubs.Length
            }
        });
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("config")]
    public async Task<IActionResult> UpdateConfig([FromBody] UpdateScheduledDiscoveryConfigRequest request)
    {
        try
        {
            var updated = await _scheduledDiscovery.UpdateConfigAsync(request);
            return Ok(new
            {
                config = updated,
                nextRunUtc = ComputeNextRunUtc(updated),
                message = updated.Enabled
                    ? $"Daily scheduler set to {updated.Hour:D2}:{updated.Minute:D2} IST for {updated.Region}."
                    : "Daily potential leads scheduler paused."
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("run")]
    public async Task<IActionResult> TriggerRun([FromBody] TriggerScheduledDiscoveryRequest? request = null)
    {
        var config = await _scheduledDiscovery.GetConfigAsync();
        var region = string.IsNullOrWhiteSpace(request?.Region)
            ? config.Region
            : ScheduledDiscoveryService.NormalizeRegion(request.Region);

        var jobId = _jobs.Enqueue<IScheduledDiscoveryService>(
            s => s.RunScheduledDiscoveryAsync(region, true, CancellationToken.None));

        return Accepted(new
        {
            jobId,
            region,
            message = $"Potential leads scan for {region} queued in the background."
        });
    }

    [HttpPost("import")]
    public async Task<IActionResult> ImportToCrm([FromBody] ImportScheduledLeadsRequest request)
    {
        var owner = UserId;
        if (owner == Guid.Empty) return Unauthorized();
        var service = string.IsNullOrWhiteSpace(request.Service) ? "Any" : request.Service;
        if (request.BusinessIds is not { Length: >= 1 and <= 20 } || !DiscoveryRanking.ValidService(service) || request.MinimumScore is < 0 or > 100)
            return BadRequest("Select 1–20 listings and a supported service/score.");

        var ids = request.BusinessIds.Distinct().ToArray();
        await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var company = CompanyContext.ResolveCompany(User, Request);
        var config = await _scheduledDiscovery.GetConfigAsync();
        var businesses = await _db.Businesses.Include(b => b.WebsiteAnalysis).Where(b => ids.Contains(b.Id)).ToListAsync();
        var proofs = await DailyQualificationService.ReadAsync(_db, businesses);
        var existing = await CompanyContext.FilterLeads(_db.Leads, User, Request, owner).Where(l => ids.Contains(l.BusinessId)).ToListAsync();

        var imported = new List<object>();
        var skipped = new List<object>();
        var created = new List<Lead>();

        foreach (var id in ids)
        {
            var b = businesses.FirstOrDefault(x => x.Id == id);
            if (b == null || !proofs.TryGetValue(b.Id, out var proof) || DailyQualificationService.Rank(b, proof) == null)
            {
                skipped.Add(new { businessId = id, reason = "Fresh business, website and contact verification must pass before daily lead import." });
                continue;
            }
            var duplicate = existing.FirstOrDefault(l => l.BusinessId == id);
            if (duplicate != null)
            {
                skipped.Add(new { businessId = id, leadId = duplicate.Id, reason = "Already in your CRM" });
                continue;
            }

            var dailyService = proof.Service;
            if (service != "Any" && service != dailyService) { skipped.Add(new { businessId = id, reason = "Website service does not match" }); continue; }
            var row = DailyQualificationService.Rank(b, proof)!;
            var opportunity = row.Recommended;
            if (opportunity.Score < Math.Max(request.MinimumScore, config.MinScore))
            {
                skipped.Add(new { businessId = id, reason = "Below selected score" });
                continue;
            }

            var evidence = new DiscoveryImportEvidence(
                opportunity.Service,
                opportunity.Score,
                opportunity.Confidence,
                opportunity.Evidence.Take(3).Select(e => e.Length > 150 ? e[..150] : e).ToArray(),
                row.Source.Provider,
                row.Source.Url,
                row.Source.ObservedAt,
                row.Source.FromCache,
                DiscoveryRanking.Version);

            var details = JsonSerializer.Serialize(evidence, new JsonSerializerOptions { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) });
            if (details.Length > 1000)
                details = JsonSerializer.Serialize(evidence with { Evidence = ["Review saved business facts and audit to qualify this service."] });
            if (details.Length > 1000)
            {
                skipped.Add(new { businessId = id, reason = "Provider reference is too long" });
                continue;
            }

            var lead = new Lead { BusinessId = id, AssignedUserId = owner, CompanySlug = company, Tags = $"scheduled-discovery;service:{opportunity.Service}" };
            lead.Timelines.Add(new LeadTimeline { LeadId = lead.Id, ActionType = DiscoveryRanking.EventType, Details = details, PerformedByUserId = owner });
            _db.Leads.Add(lead);
            created.Add(lead);
            imported.Add(new { businessId = id, leadId = lead.Id, service = opportunity.Service, opportunity.Score });
        }

        try
        {
            await _db.SaveChangesAsync();
            if (transaction != null) await transaction.CommitAsync();
        }
        catch (DbUpdateException) { return Conflict(new { message = "Import conflicted with another update. Refresh and retry." }); }
        catch (System.Data.Common.DbException) { return Conflict(new { message = "Import could not be confirmed. Refresh and retry." }); }

        var auditsQueued = 0;
        foreach (var lead in created)
        {
            try { _jobs.Enqueue<IWebsiteAnalysisService>(s => s.AnalyzeWebsiteAsync(lead.BusinessId)); auditsQueued++; }
            catch { }
        }

        return Ok(new { imported, skipped, auditsQueued, outreachSent = false });
    }
}
