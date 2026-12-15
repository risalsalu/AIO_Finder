using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public record ImportReviewProspectsRequest([Required, MinLength(1), MaxLength(50)] Guid[] BusinessIds);

// A separate, explicit prospect import. It never writes verification proofs.
[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/scheduled-leads")]
public class ReviewProspectImportController(AppDbContext db) : ControllerBase
{
    [HttpPost("import-prospects")]
    public async Task<IActionResult> Import([FromBody] ImportReviewProspectsRequest request)
    {
        if (request.BusinessIds is not { Length: >= 1 and <= 50 }) return BadRequest("Select 1–50 real source records.");
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var owner)) return Unauthorized();
        var company = CompanyContext.ResolveCompany(User, Request);
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var existing = await db.Leads.Include(l => l.Business).Where(l => l.CompanySlug == company).ToListAsync();
        var seenIds = existing.Select(l => l.BusinessId).ToHashSet();
        var phones = existing.Select(l => BusinessQuality.NormalizePhone(l.Business.Phone)).Where(p => p.Length > 0).ToHashSet();
        static string Identity(Business b) => Regex.Replace($"{b.Name}|{b.City}", @"[^\p{L}\p{N}]", "").ToUpperInvariant();
        var names = existing.Select(l => Identity(l.Business)).ToHashSet();
        var businesses = await db.Businesses.AsNoTracking().Where(b => request.BusinessIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id);
        var imported = new List<object>(); var skipped = new List<object>();
        foreach (var id in request.BusinessIds.Distinct())
        {
            if (!businesses.TryGetValue(id, out var b) || DiscoveryRanking.Source(b) is not { } source ||
                DiscoveryRanking.DailyWebsiteFit(b) == null || !string.Equals(b.State, "Kerala", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(b.City) || !string.IsNullOrWhiteSpace(b.Website) || BusinessQuality.PermanentlyClosed(b.BusinessStatus) ||
                BusinessQuality.NormalizePhone(b.Phone).Length == 0 || Regex.IsMatch(b.Name, @"\b(government|govt|ktdc|oyo|treebo|fabhotel|marriott|hilton|hyatt|zostel)\b", RegexOptions.IgnoreCase))
            { skipped.Add(new { businessId = id, reason = "Requires an eligible Kerala source listing, phone, and no saved website; known closed, government and named chains excluded." }); continue; }
            var phone = BusinessQuality.NormalizePhone(b.Phone);
            if (seenIds.Contains(id) || phones.Contains(phone) || names.Contains(Identity(b)))
            { skipped.Add(new { businessId = id, reason = "Existing or duplicate business/contact." }); continue; }
            var lead = new Lead { BusinessId = id, AssignedUserId = owner, CompanySlug = company,
                Tags = "needs-verification;kerala-website-prospect;website-unconfirmed",
                Notes = $"Needs verification. Public source: {source.Url}\nNo website is saved in the source record. Website absence, parent/shared websites, contact ownership, current operating status and buying interest are NOT confirmed. Complete checks before outreach." };
            lead.Timelines.Add(new LeadTimeline { LeadId = lead.Id, ActionType = "ProspectImportedForReview",
                Details = JsonSerializer.Serialize(new { source.Provider, source.Url, verification = "Needs verification", website = "No website recorded; search not confirmed", outreachSent = false }), PerformedByUserId = owner });
            db.Leads.Add(lead); seenIds.Add(id); phones.Add(phone); names.Add(Identity(b));
            imported.Add(new { businessId = id, leadId = lead.Id, status = "New", verification = "Needs verification" });
        }
        await db.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return Ok(new { imported, skipped, outreachSent = false });
    }
}
