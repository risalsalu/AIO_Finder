using System.Security.Claims;
using Hangfire;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/workspace")]
public class WorkspaceController(AppDbContext db) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private IQueryable<Lead> Visible() => CompanyContext.FilterLeads(db.Leads, User, Request, UserId);
    private static bool ValidPage(int page, int pageSize) => page is >= 1 and <= 1000000 && pageSize is >= 1 and <= 100;

    [HttpGet("accounts")]
    public async Task<IActionResult> Accounts(string view = "followups", bool dueOnly = false, int page = 1, int pageSize = 25)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!ValidPage(page, pageSize) || view is not ("followups" or "clients")) return BadRequest("Invalid account filters.");
        var query = Visible().AsNoTracking();
        query = view == "clients" ? query.Where(l => l.Status == LeadStatus.Won) :
            query.Where(l => l.ReminderDate != null && l.Status != LeadStatus.Won && l.Status != LeadStatus.Lost);
        if (dueOnly) query = query.Where(l => l.ReminderDate <= DateTime.UtcNow);
        var total = await query.CountAsync();
        var items = await query.OrderBy(l => l.ReminderDate).ThenBy(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new { l.Id, l.Status, l.ReminderDate, l.CreatedAt, name = l.Business.Name, category = l.Business.Category,
                city = l.Business.City, phone = l.Business.Phone, email = l.Business.Email }).ToArrayAsync();
        return Ok(new { total, page, pageSize, items });
    }

    [HttpGet("activity")]
    public async Task<IActionResult> Activity(int page = 1, int pageSize = 25, bool importsOnly = false)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!ValidPage(page, pageSize)) return BadRequest("Invalid pagination.");
        var visibleIds = Visible().Select(l => l.Id);
        var query = db.LeadTimelines.AsNoTracking().Where(t => visibleIds.Contains(t.LeadId));
        if (importsOnly) query = query.Where(t => t.ActionType == DiscoveryRanking.EventType);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(t => new { t.Id, t.LeadId, name = t.Lead.Business.Name, t.ActionType, t.Details, t.CreatedAt }).ToArrayAsync();
        return Ok(new { total, page, pageSize, items });
    }

    [HttpGet("searches")]
    public async Task<IActionResult> Searches(int page = 1, int pageSize = 25)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!ValidPage(page, pageSize)) return BadRequest("Invalid pagination.");
        var isScopedToCompany = User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User);
        var company = CompanyContext.ResolveCompany(User, Request);
        var query = db.SearchHistories.AsNoTracking().Where(s => isScopedToCompany ? s.CompanySlug == company : s.UserId == UserId);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(s => new { s.Id, s.Category, s.Latitude, s.Longitude, s.Radius, s.ResultsCount, s.CreatedAt }).ToArrayAsync();
        return Ok(new { total, page, pageSize, items });
    }

    [HttpGet("reports")]
    public async Task<IActionResult> Reports()
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var leads = await Visible().AsNoTracking().Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis).Include(l => l.Timelines).AsSplitQuery().ToListAsync();
        var open = leads.Where(l => l.Status != LeadStatus.Won && l.Status != LeadStatus.Lost && !l.Business.IsDemo).ToArray();
        var scores = open.SelectMany(ProspectsController.Score).ToArray();
        return Ok(new { totalLeads = leads.Count, openLeads = open.Length, won = leads.Count(l => l.Status == LeadStatus.Won),
            overdue = open.Count(l => l.ReminderDate <= DateTime.UtcNow),
            stages = Enum.GetValues<LeadStatus>().Select(s => new { name = s.ToString(), count = leads.Count(l => l.Status == s) }),
            services = ProspectsController.Services.Select(s => new { service = s, candidates = scores.Count(o => o.Service == s && o.Score >= 30),
                qualified = scores.Count(o => o.Service == s && o.Score >= 60 && o.Confidence == "High") }),
            discoveryImports = leads.SelectMany(l => l.Timelines).Count(t => t.ActionType == DiscoveryRanking.EventType),
            note = "Counts reflect accessible CRM records. Service totals overlap. No assumed deal values or purchase probabilities." });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("quality")]
    public async Task<IActionResult> Quality()
    {
        var businesses = await db.Businesses.AsNoTracking().ToListAsync();
        var provider = businesses.Where(b => DiscoveryRanking.Source(b) != null).ToArray();
        var duplicates = provider.GroupBy(b => $"{b.Name.Trim().ToLowerInvariant()}|{b.City?.Trim().ToLowerInvariant()}")
            .Where(g => g.Count() > 1).Take(50).Select(g => new { name = g.First().Name, city = g.First().City, count = g.Count() });
        return Ok(new { total = businesses.Count, providerListings = provider.Length, unsupportedSources = businesses.Count - provider.Length,
            noWebsite = provider.Count(b => string.IsNullOrWhiteSpace(b.Website)), noContact = provider.Count(b => !DiscoveryRanking.HasContact(b)),
            duplicates, note = "Possible duplicates require review; branches can share names. No records are merged or deleted here." });
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("operations")]
    public async Task<IActionResult> Operations()
    {
        var database = await db.Database.CanConnectAsync();
        object queue;
        try
        {
            var monitoring = JobStorage.Current.GetMonitoringApi();
            var stats = monitoring.GetStatistics();
            queue = new { available = true, stats.Enqueued, stats.Processing, stats.Failed, stats.Succeeded, servers = monitoring.Servers().Count };
        }
        catch { queue = new { available = false }; }
        var now = DateTime.UtcNow;
        return Ok(new { database, queue, savedBusinesses = await db.Businesses.CountAsync(),
            cachedSearches = await db.ApiCaches.CountAsync(c => c.CacheKey.StartsWith("nearby_search:") && c.ExpiresAt > now),
            discoverySnapshots = await db.ApiCaches.CountAsync(c => c.CacheKey.StartsWith("ranked-discovery:") && c.ExpiresAt > now),
            serverTime = now, outreachAutomation = "Disabled", note = "The Node directory CLI is independent; it is not started by this screen." });
    }
}
