using System.Text.RegularExpressions;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Services;
public static class WorkbenchContext
{
    public static async Task<List<AgentRagDocument>> Knowledge(AppDbContext db, string company, string question, int limit, CancellationToken ct, Guid? creatorId = null)
    {
        var words = Regex.Matches(question.ToLowerInvariant(), @"\w+").Select(m => m.Value).Where(w => w.Length > 2).ToHashSet();
        var entries = await db.CompanyKnowledge.AsNoTracking().Where(k => k.CompanySlug == company && k.Status == "Approved" && (!creatorId.HasValue || k.CreatedById == creatorId))
            .OrderByDescending(k => k.UpdatedAt ?? k.CreatedAt).Take(200).ToListAsync(ct);
        return entries.Select(k => new { Entry = k, Score = words.Count(w => (k.Title + " " + k.Content).Contains(w, StringComparison.OrdinalIgnoreCase)) })
            .OrderByDescending(k => k.Score).ThenBy(k => k.Entry.Id).Take(limit)
            .Select(k => new AgentRagDocument(k.Entry.Id, SalesWorkspace.Clip(k.Entry.Title, 100), SalesWorkspace.Clip($"Approved {k.Entry.Category}; version {k.Entry.Version}; reference: {k.Entry.SourceUrl ?? "entered by company"}. {k.Entry.Content}", 900))).ToList();
    }
    public static IQueryable<Guid> OptedLeadIds(AppDbContext db, string company) => db.SalesInteractions.AsNoTracking()
        .Where(i => i.CompanySlug == company && i.Direction == "inbound" && (i.Body.ToLower().Contains("do not contact") || i.Body.ToLower().Contains("don't contact") ||
            i.Body.ToLower().Contains("do not call") || i.Body.ToLower().Contains("stop messaging") || i.Body.ToLower().Contains("unsubscribe") || i.Body.ToLower().Contains("not interested")))
        .Select(i => i.LeadId).Distinct();
    public static async Task<bool> HasOptOut(AppDbContext db, Lead lead, CancellationToken ct) => SalesWorkspace.Suppressed(lead) || await OptedLeadIds(db, lead.CompanySlug).AnyAsync(id => id == lead.Id, ct);
}
