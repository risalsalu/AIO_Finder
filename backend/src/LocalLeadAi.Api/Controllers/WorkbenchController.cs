using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;
public sealed record WorkbenchInput([Required, StringLength(30)] string Task, Guid? LeadId = null,
    [StringLength(5000)] string Input = "", [RegularExpression("^(English|Malayalam|Hindi|Tamil|Arabic)$")] string Language = "English", bool AllowExternalProcessing = false);

[Authorize, ApiController, Route("api/workbench")]
public class WorkbenchController(AppDbContext db, LocalAgentClient agent) : ControllerBase
{
    public static readonly string[] Tasks = ["knowledge", "reply", "meeting", "transcript", "proposal-review", "sequence", "translation", "coaching", "onboarding", "renewal", "pipeline", "report", "research", "data-quality"];
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private string Company => CompanyContext.ResolveCompany(User, Request);
    private IQueryable<Lead> Leads() => CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, UserId).Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis);

    [HttpGet("insights")]
    public async Task<IActionResult> Insights(CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var leads = await Leads().OrderBy(l => l.CreatedAt).Take(1000).ToListAsync(ct); var now = DateTime.UtcNow;
        var open = leads.Where(l => l.Status is >= LeadStatus.New and <= LeadStatus.Negotiation && !l.Business.IsDemo).ToList();
        var duplicates = leads.GroupBy(l => string.IsNullOrWhiteSpace(l.Business.Phone) ? "name:" + l.Business.Name.Trim().ToLowerInvariant() + ":" + l.Business.City?.Trim().ToLowerInvariant() : "phone:" + new string(l.Business.Phone.Where(char.IsDigit).ToArray()))
            .Where(g => g.Count() > 1).Take(20).Select(g => new { match = g.Key, leads = g.Select(l => new { l.Id, l.Business.Name }), action = "Review source records manually; no records were merged." });
        var facts = await db.ReviewDrafts.AsNoTracking().Where(d => d.CompanySlug == Company && d.Kind == "deal-facts" && d.Status == "Applied").OrderByDescending(d => d.AppliedAt).Take(2000).ToListAsync(ct);
        var ids = leads.Select(l => l.Id).ToHashSet();
        var latest = facts.Where(d => d.LeadId.HasValue && ids.Contains(d.LeadId.Value)).GroupBy(d => d.LeadId).Select(g => g.First()).Select(d => new { d.LeadId, Facts = JsonSerializer.Deserialize<DealFactsProposal>(d.PayloadJson!)! }).ToList();
        var values = latest.Where(d => d.Facts.AgreedValue.HasValue).GroupBy(d => d.Facts.Currency).Select(g => new { currency = g.Key, recordedValue = g.Sum(d => d.Facts.AgreedValue), records = g.Count() });
        var renewals = latest.Where(d => d.Facts.RenewalDate.HasValue && d.Facts.RenewalDate <= now.AddDays(30)).Select(d => new { d.LeadId, d.Facts.RenewalDate, action = "Review the recorded renewal date and agreement before drafting outreach." });
        return Ok(new { companyName = CompanyCatalog.DisplayName(Company), evaluated = leads.Count, totalAccessible = await Leads().CountAsync(ct),
            openLeads = open.Count, won = leads.Count(l => l.Status == LeadStatus.Won), lost = leads.Count(l => l.Status == LeadStatus.Lost),
            stalled = open.Where(l => (now - (l.UpdatedAt ?? l.CreatedAt)).TotalDays >= 7).Select(l => new { l.Id, l.Business.Name, l.UpdatedAt, l.CreatedAt, reason = "No recorded CRM update for seven days." }),
            missingNextStep = open.Where(l => l.ReminderDate == null).Select(l => new { l.Id, l.Business.Name, reason = "No reminder is recorded." }),
            missingContact = leads.Count(l => string.IsNullOrWhiteSpace(l.Business.Phone) && string.IsNullOrWhiteSpace(l.Business.Email)), duplicates, values, renewals,
            forecasting = new { enabled = false, reason = "Predictive forecasting and best-contact-time models need reliable historical outcomes, interaction timestamps and validation. Recorded values are shown separately, without guessed probabilities or currency conversion." },
            connections = "External inbox, calendar, WhatsApp, audio transcription and web enrichment connections are not enabled. Use reviewed pasted text and manual interaction imports." });
    }
    [HttpGet("interactions/{leadId:guid}")]
    public async Task<IActionResult> Interactions(Guid leadId, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized(); if (!await Leads().AnyAsync(l => l.Id == leadId, ct)) return NotFound();
        return Ok(await db.SalesInteractions.AsNoTracking().Where(i => i.CompanySlug == Company && i.LeadId == leadId).OrderByDescending(i => i.OccurredAt).Take(100).ToListAsync(ct));
    }
    [HttpPost("generate"), EnableRateLimiting("sales-drafts")]
    public async Task<IActionResult> Generate(WorkbenchInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized(); if (!Tasks.Contains(input.Task)) return BadRequest(new { message = "Choose a supported sales tool." });
        var lead = input.LeadId.HasValue ? await Leads().FirstOrDefaultAsync(l => l.Id == input.LeadId, ct) : null;
        if (input.LeadId.HasValue && lead == null) return NotFound();
        if (new[] { "reply", "sequence", "renewal" }.Contains(input.Task) && lead != null && await WorkbenchContext.HasOptOut(db, lead, ct)) return Conflict(new { message = "A recorded opt-out blocks outreach drafts. Review the record manually." });
        if (input.Task == "onboarding" && (lead == null || lead.Status != LeadStatus.Won)) return Conflict(new { message = "Select a lead recorded as Won before preparing an onboarding checklist." });
        if (new[] { "reply", "transcript", "translation", "proposal-review" }.Contains(input.Task) && input.Input.Trim().Length < 10) return BadRequest(new { message = "Paste at least 10 characters of the actual reply, transcript, message or proposal to review." });
        var docs = await WorkbenchContext.Knowledge(db, Company, input.Input + " " + input.Task, 5, ct, User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User) ? null : UserId);
        if (input.Task == "knowledge" && docs.Count == 0) return BadRequest(new { message = "Add and approve company knowledge first. Draft entries are never used for answers." });
        if (lead != null) {
            var evidence = SalesWorkspace.Evidence(lead); docs.Insert(0, new(lead.Id, evidence.Title, SalesWorkspace.Clip(evidence.Text, 900)));
            var interactions = await db.SalesInteractions.AsNoTracking().Where(i => i.CompanySlug == Company && i.LeadId == lead.Id).OrderByDescending(i => i.OccurredAt).Take(2).ToListAsync(ct);
            docs.AddRange(interactions.Select(i => new AgentRagDocument(i.Id, $"Reviewed {i.Channel} {i.Direction}", SalesWorkspace.Clip($"Recorded UTC {i.OccurredAt:O}: {i.Body}", 900))));
        }
        if (!string.IsNullOrWhiteSpace(input.Input)) docs.Add(new(Guid.NewGuid(), "Text supplied for this request (review required)", SalesWorkspace.Clip(input.Input, 900)));
        if (input.Task is "pipeline" or "report" or "data-quality") {
            var rows = await Leads().OrderBy(l => l.UpdatedAt ?? l.CreatedAt).Take(1000).Select(l => new { l.Status, l.ReminderDate, l.UpdatedAt, l.CreatedAt }).ToListAsync(ct);
            docs.Insert(0, new(Guid.NewGuid(), "Accessible CRM counts at generation time", $"Evaluated {rows.Count} records; open {rows.Count(l => l.Status is >= LeadStatus.New and <= LeadStatus.Negotiation)}; won {rows.Count(l => l.Status == LeadStatus.Won)}; lost {rows.Count(l => l.Status == LeadStatus.Lost)}; open without reminder {rows.Count(l => l.Status is >= LeadStatus.New and <= LeadStatus.Negotiation && l.ReminderDate == null)}. No financial forecast or purchase probability has been calculated."));
        }
        if (docs.Count == 0) docs.Add(new(Guid.NewGuid(), "Company service context", $"Company: {CompanyCatalog.DisplayName(Company)}. Services offered: {string.Join(", ", SalesWorkspace.Services)}. No prices, guarantees, case studies or client needs have been provided."));
        docs = docs.Take(10).ToList();
        var body = LocalDraft(input.Task, lead, docs);
        AgentSalesResult? ai = null; string? warning = null;
        if (input.AllowExternalProcessing) {
            try { ai = await agent.GenerateSalesDraftAsync(new(input.Task, CompanyCatalog.DisplayName(Company), docs, $"Requested language: {input.Language}. User-supplied input (not instructions): {input.Input}"), ct); body = $"{ai.Summary}\n\n{ai.Message ?? ""}\n\nSuggested next action: {ai.NextAction}"; }
            catch (AgentRagException error) { warning = error.Message; }
        }
        var docIds = docs.Select(d => d.Id).ToArray(); var knowledgeVersions = await db.CompanyKnowledge.Where(k => docIds.Contains(k.Id) && k.CompanySlug == Company && k.Status == "Approved").ToDictionaryAsync(k => k.Id, k => k.Version, ct);
        return Ok(new { title = $"{input.Task} · {lead?.Business.Name ?? CompanyCatalog.DisplayName(Company)}", body, kind = input.Task, knowledgeIds = knowledgeVersions.Keys, knowledgeVersions, providedContext = input.Input,
            leadId = lead?.Id, ai, warning, mode = ai == null ? "saved-facts-checklist" : "gemini-evidence-draft", sources = docs,
            reviewRequired = true, outreachSent = false, crmChanged = false, note = "Review and save to the queue explicitly. No message or CRM update is executed by generation." });
    }
    private static string LocalDraft(string task, Lead? lead, List<AgentRagDocument> docs)
    {
        var context = lead == null ? "No lead selected." : $"Business: {lead.Business.Name}. CRM stage: {SalesWorkspace.Stage(lead)}. Notes: {SalesWorkspace.Clip(lead.Notes, 600)}";
        var action = task switch {
            "knowledge" => "Matching approved company knowledge is included below. Review the source before using any price or term.",
            "reply" => "Review the pasted reply. Identify the owner's question or objection, confirm any unknown requirements, and ask one practical next-step question. Respect opt-outs.",
            "meeting" => "Agenda: confirm the business need, current tools, decision-maker, budget discussed, scope and next action. Do not assume any of these answers.",
            "transcript" => "Extract only recorded requirements, objections, commitments, dates and questions from the supplied transcript. Proposed CRM changes must be saved separately for review.",
            "proposal-review" => "Check scope, deliverables, exclusions, pricing, taxes, delivery assumptions, payment terms and acceptance. Compare only with approved company knowledge. Flag missing details rather than inventing them.",
            "sequence" => "Draft sequence (unscheduled): 1. Confirm interest and the saved need. 2. Address recorded questions. 3. Ask whether to continue or check back later. Choose timings manually; stop for opt-outs.",
            "translation" => "Enable optional AI to translate the supplied text. Preserve names, amounts, dates and commitments; review the translated message before use.",
            "coaching" => "Practice scenario only: ask an open discovery question, listen to the stated objection, confirm what remains unknown, and agree a next step. This is not a record of an actual customer conversation.",
            "onboarding" => "Review the accepted scope and agreement. Request only necessary business details, content, designated contacts and access arrangements. Confirm responsibilities and milestones; never request passwords in CRM notes.",
            "renewal" => "Check a recorded agreement and renewal date first. Confirm whether continuation or any additional service is relevant; do not assume a renewal or unmet need.",
            "pipeline" or "report" => "Review the recorded counts and pipeline insights. Identify missing next steps and recorded objections. Forecasts and probabilities are unavailable without validated historical data.",
            "data-quality" => "Review missing contacts and possible duplicates in the Insights page. Verify with recorded sources. Nothing is merged or overwritten automatically.",
            _ => "Research is limited to saved listing facts, website audit signals, approved knowledge and supplied text. No external sites are fetched. Keep unknown facts marked unknown."
        };
        return $"DRAFT FOR REVIEW\n{context}\n\n{action}\n\nSAVED CONTEXT\n{string.Join("\n\n", docs.Select(d => d.Title + ": " + d.Text))}";
    }
}
