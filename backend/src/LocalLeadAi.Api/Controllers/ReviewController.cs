using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public sealed record CrmProposal([Range(1, 8)] int? Status = null, bool ReplaceNotes = false, [StringLength(4000)] string? Notes = null,
    bool ChangeReminder = false, DateTime? ReminderDate = null);
public sealed record InteractionProposal([Required, RegularExpression("^(email|whatsapp|call|meeting|note)$")] string Channel,
    [Required, RegularExpression("^(inbound|outbound|internal)$")] string Direction, DateTime OccurredAt);
public sealed record DealFactsProposal([Range(typeof(decimal), "0", "1000000000")] decimal? AgreedValue,
    [Required, RegularExpression("^(INR|USD|AED|EUR|GBP)$")] string Currency, DateTime? ExpectedCloseDate = null, DateTime? RenewalDate = null);
public sealed record SaveReviewInput([Required, StringLength(30)] string Kind, [Required, StringLength(180)] string Title,
    [Required, StringLength(16000)] string Body, Guid? LeadId = null, CrmProposal? Crm = null,
    InteractionProposal? Interaction = null, DealFactsProposal? Deal = null, [MaxLength(5)] Guid[]? KnowledgeIds = null, [StringLength(5000)] string? ProvidedContext = null, Dictionary<Guid, int>? KnowledgeVersions = null);
public sealed record EditReviewInput([Range(1, int.MaxValue)] int Version, [Required, StringLength(180)] string Title, [Required, StringLength(16000)] string Body);
public sealed record ReviewDecisionInput([Range(1, int.MaxValue)] int Version);

[Authorize, ApiController, Route("api/reviews")]
public class ReviewController(AppDbContext db) : ControllerBase
{
    private static readonly string[] Kinds = ["message", "proposal", "crm-change", "interaction", "deal-facts", "reply", "meeting", "transcript", "sequence", "translation", "coaching", "onboarding", "renewal", "pipeline", "report", "research", "proposal-review", "knowledge", "data-quality"];
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private string Company => CompanyContext.ResolveCompany(User, Request);
    private IQueryable<Lead> Leads() => CompanyContext.FilterLeads(db.Leads, User, Request, UserId).Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis);
    private IQueryable<ReviewDraft> Visible()
    {
        var ids = Leads().Select(l => l.Id);
        return db.ReviewDrafts.Where(d => d.CompanySlug == Company && (User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User) || d.CreatedById == UserId) && (d.LeadId == null || ids.Contains(d.LeadId.Value)));
    }
    public static string Fingerprint(Lead lead) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { lead.Status, lead.Notes, lead.ReminderDate, lead.UpdatedAt, lead.Business.Name, lead.Business.Website, lead.Business.Phone, lead.Business.BusinessStatus, lead.Business.City, lead.Business.Address }))));
    private void Record(ReviewDraft d, string action) => db.ReviewRevisions.Add(new() { DraftId = d.Id, Version = d.Version, Title = d.Title, Body = d.Body, PayloadJson = d.PayloadJson, Status = d.Status, ActorId = UserId, Action = action });
    private async Task<bool> KnowledgeStale(ReviewDraft draft, CancellationToken ct)
    {
        var sources = (JsonSerializer.Deserialize<SalesEvidence[]>(draft.SourcesJson) ?? []).Where(s => s.Title.Contains(" · approved version ")).ToArray();
        if (sources.Length == 0) return false;
        var ids = sources.Select(s => s.Id).ToArray();
        var entries = await db.CompanyKnowledge.AsNoTracking().Where(k => k.CompanySlug == Company && ids.Contains(k.Id)).ToListAsync(ct);
        return sources.Any(s => !entries.Any(k => k.Id == s.Id && k.Status == "Approved" && s.Title.EndsWith($" · approved version {k.Version}", StringComparison.Ordinal)));
    }
    private async Task<IActionResult?> Save(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return null; }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "This draft changed in another session. Refresh before reviewing it." }); }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: "23505" } || error.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 }) { return Conflict(new { message = "A concurrent revision already exists. Refresh this draft." }); }
    }
    [HttpGet]
    public async Task<IActionResult> List(string status = "Pending", int page = 1, CancellationToken ct = default)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (page < 1 || page > 100000 || !new[] { "All", "Pending", "Approved", "Rejected", "Applied" }.Contains(status)) return BadRequest();
        var query = Visible().AsNoTracking(); if (status != "All") query = query.Where(d => d.Status == status);
        return Ok(new { total = await query.CountAsync(ct), page, items = await query.OrderByDescending(d => d.UpdatedAt ?? d.CreatedAt).Skip((page - 1) * 25).Take(25).ToListAsync(ct), companyName = CompanyCatalog.DisplayName(Company) });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var draft = await Visible().AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct); if (draft == null) return NotFound();
        var lead = draft.LeadId.HasValue ? await Leads().AsNoTracking().FirstOrDefaultAsync(l => l.Id == draft.LeadId, ct) : null;
        return Ok(new { draft, revisions = await db.ReviewRevisions.AsNoTracking().Where(r => r.DraftId == id).OrderByDescending(r => r.Version).ToListAsync(ct),
            currentLead = lead == null ? null : new { lead.Status, lead.Notes, lead.ReminderDate, lead.UpdatedAt, lead.Business.Phone, lead.Business.BusinessStatus, lead.Business.Website }, stale = lead != null && draft.LeadFingerprint != Fingerprint(lead), knowledgeStale = await KnowledgeStale(draft, ct) });
    }
    [HttpPost]
    public async Task<IActionResult> Create(SaveReviewInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!Kinds.Contains(input.Kind) || string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.Body)) return BadRequest(new { message = "Choose a supported draft type and provide a title and body." });
        var lead = input.LeadId.HasValue ? await Leads().AsNoTracking().FirstOrDefaultAsync(l => l.Id == input.LeadId, ct) : null;
        if (input.LeadId.HasValue && lead == null) return NotFound();
        if (input.Kind is "crm-change" or "interaction" or "deal-facts" && lead == null) return BadRequest(new { message = "Select an accessible lead for this proposed change." });
        if ((input.Kind == "crm-change" && (input.Crm == null || (input.Crm.Status == null && !input.Crm.ReplaceNotes && !input.Crm.ChangeReminder))) ||
            (input.Kind == "interaction" && (input.Interaction == null || input.Body.Length > 8000)) || (input.Kind == "deal-facts" && input.Deal == null)) return BadRequest(new { message = "Complete the structured fields for this proposed change." });
        if (input.Interaction?.OccurredAt > DateTime.UtcNow.AddMinutes(5)) return BadRequest(new { message = "Record completed interactions, not future activity." });
        var payload = input.Kind switch { "crm-change" => JsonSerializer.Serialize(input.Crm), "interaction" => JsonSerializer.Serialize(input.Interaction), "deal-facts" => JsonSerializer.Serialize(input.Deal), _ => null };
        var sources = new List<SalesEvidence>(); if (lead != null) sources.Add(SalesWorkspace.Evidence(lead));
        if (input.KnowledgeIds?.Length > 0) {
            var requested = input.KnowledgeIds.Distinct().ToArray();
            var knowledge = await db.CompanyKnowledge.AsNoTracking().Where(k => requested.Contains(k.Id) && k.CompanySlug == Company && k.Status == "Approved" && (User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User) || k.CreatedById == UserId)).ToListAsync(ct);
            if (knowledge.Count != requested.Length || knowledge.Any(k => input.KnowledgeVersions == null || !input.KnowledgeVersions.TryGetValue(k.Id, out var version) || version != k.Version)) return BadRequest(new { message = "An approved company source changed or is no longer accessible. Regenerate and review the draft." });
            sources.AddRange(knowledge.Select(k => new SalesEvidence(k.Id, $"{k.Title} · approved version {k.Version}", SalesWorkspace.Clip(k.Content, 900))));
        }
        if (!string.IsNullOrWhiteSpace(input.ProvidedContext)) sources.Add(new(Guid.NewGuid(), "Text supplied by the reviewer", input.ProvidedContext));
        var sourceJson = JsonSerializer.Serialize(sources); if (sourceJson.Length > 80000) return BadRequest(new { message = "Evidence is too long. Shorten the supplied context." });
        var d = new ReviewDraft { CompanySlug = Company, LeadId = lead?.Id, Kind = input.Kind, Title = input.Title.Trim(), Body = input.Body.Trim(), CreatedById = UserId,
            PayloadJson = payload, LeadFingerprint = lead == null ? null : Fingerprint(lead), SourcesJson = sourceJson };
        db.ReviewDrafts.Add(d); Record(d, "Created for review"); var error = await Save(ct); return error ?? Ok(new { draft = d, outreachSent = false, crmChanged = false });
    }
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, EditReviewInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var d = await Visible().FirstOrDefaultAsync(d => d.Id == id, ct); if (d == null) return NotFound();
        if (d.Version != input.Version || d.Status == "Applied") return Conflict(new { message = "Refresh this draft. Applied changes cannot be edited." });
        if (d.Kind == "contact-change" && d.LeadId.HasValue && d.LeadFingerprint != Fingerprint(await Leads().AsNoTracking().FirstAsync(l => l.Id == d.LeadId, ct))) return Conflict(new { message = "Contact details changed. Run the official website check again; editing prose cannot refresh old evidence." });
        if (string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.Body) || (d.Kind == "interaction" && input.Body.Length > 8000)) return BadRequest();
        d.Body = input.Body.Trim(); d.Title = input.Title.Trim(); d.Status = "Pending"; d.ReviewedAt = null; d.ReviewedById = null; d.UpdatedAt = DateTime.UtcNow; d.Version++;
        // Rebase only through an explicit edit; approval alone never clears a stale record.
        if (d.LeadId.HasValue) d.LeadFingerprint = Fingerprint((await Leads().AsNoTracking().FirstAsync(l => l.Id == d.LeadId, ct)));
        Record(d, "Edited; requires review again"); var error = await Save(ct); return error ?? Ok(d);
    }
    [HttpPost("{id:guid}/{decision}")]
    public async Task<IActionResult> Decide(Guid id, string decision, ReviewDecisionInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!new[] { "approve", "reject", "apply" }.Contains(decision)) return BadRequest();
        var d = await Visible().FirstOrDefaultAsync(d => d.Id == id, ct); if (d == null) return NotFound();
        if (d.Version != input.Version || d.Status == "Applied") return Conflict(new { message = "This draft was changed or already applied. Refresh it." });
        if (decision is "approve" or "apply" && await KnowledgeStale(d, ct)) return Conflict(new { message = "Approved company knowledge changed or was withdrawn. Regenerate this draft from the current approved sources." });
        if (decision == "apply") {
            if (d.Status != "Approved" || d.Kind is not ("crm-change" or "interaction" or "deal-facts" or "contact-change") || !d.LeadId.HasValue) return Conflict(new { message = "Only an approved structured change can be applied. Messages are never sent by this queue." });
            var lead = await Leads().FirstAsync(l => l.Id == d.LeadId, ct);
            if (d.LeadFingerprint != Fingerprint(lead)) return Conflict(new { message = "The CRM record changed since this draft was saved. Review the current record and explicitly edit/rebase the draft first." });
            if (d.Kind == "contact-change") {
                var patch = JsonSerializer.Deserialize<WebsiteContactProposal>(d.PayloadJson!);
                if (patch == null || patch.CheckedAt < DateTime.UtcNow.AddDays(-1) || patch.CheckedAt > DateTime.UtcNow.AddMinutes(1)) return Conflict(new { message = "Website evidence expired. Run a fresh check before applying." });
                if (patch.Phone != null) lead.Business.Phone = patch.Phone;
                if (patch.PermanentlyClosed) lead.Business.BusinessStatus = "CLOSED_PERMANENTLY";
                lead.Business.Website = patch.Website;
                lead.Business.UpdatedAt = DateTime.UtcNow;
                lead.UpdatedAt = DateTime.UtcNow;
                var key = $"contact-verification:{lead.BusinessId}";
                var cache = await db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == key, ct);
                if (cache == null) { cache = new ApiCache { CacheKey = key }; db.ApiCaches.Add(cache); }
                var verifiedState = patch.PermanentlyClosed || BusinessQuality.PermanentlyClosed(lead.Business.BusinessStatus) ? "Closed" : "WebsiteMatched";
                var internationalPhone = BusinessQuality.NormalizePhone(lead.Business.Phone);
                cache.ResponseJson = JsonSerializer.Serialize(new ContactVerification(verifiedState, "Human-reviewed official website evidence applied. This is a website listing match, not proof of ownership or WhatsApp registration.", internationalPhone.Length > 0 ? "+" + internationalPhone : null, patch.Website, patch.CheckedAt, lead.Business.Phone));
                cache.ExpiresAt = patch.CheckedAt.AddDays(1);
            } else if (d.Kind == "crm-change") {
                var patch = JsonSerializer.Deserialize<CrmProposal>(d.PayloadJson!)!;
                if (patch.Status.HasValue) lead.Status = (LeadStatus)patch.Status;
                if (patch.ReplaceNotes) lead.Notes = patch.Notes;
                if (patch.ChangeReminder) lead.ReminderDate = patch.ReminderDate is {} date ? DateTime.SpecifyKind(date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : date, DateTimeKind.Utc) : null;
                lead.UpdatedAt = DateTime.UtcNow;
            } else if (d.Kind == "interaction") {
                var p = JsonSerializer.Deserialize<InteractionProposal>(d.PayloadJson!)!;
                db.SalesInteractions.Add(new() { CompanySlug = Company, LeadId = lead.Id, ReviewDraftId = d.Id, Channel = p.Channel, Direction = p.Direction, Body = d.Body,
                    OccurredAt = DateTime.SpecifyKind(p.OccurredAt.Kind == DateTimeKind.Local ? p.OccurredAt.ToUniversalTime() : p.OccurredAt, DateTimeKind.Utc), RecordedById = UserId });
            }
            db.LeadTimelines.Add(new() { LeadId = lead.Id, ActionType = "ReviewedChangeApplied", Details = $"Human-approved {d.Kind} applied from review {d.Id}. No outreach sent.", PerformedByUserId = UserId });
            d.Status = "Applied"; d.AppliedAt = DateTime.UtcNow;
        } else {
            if (decision == "approve" && d.Status != "Pending") return Conflict(new { message = "Only pending drafts can be approved." });
            d.Status = decision == "approve" ? "Approved" : "Rejected"; d.ReviewedById = UserId; d.ReviewedAt = DateTime.UtcNow;
        }
        d.UpdatedAt = DateTime.UtcNow; d.Version++; Record(d, decision); var error = await Save(ct);
        return error ?? Ok(new { draft = d, outreachSent = false, crmChanged = decision == "apply" });
    }
}
