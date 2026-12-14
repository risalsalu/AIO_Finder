using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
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

public sealed record SalesFollowUpInput(Guid LeadId, bool AllowExternalProcessing = false);
public sealed record SalesBriefInput(bool AllowExternalProcessing = false);
public sealed record SalesProposalInput(Guid LeadId,
    [Required, StringLength(80)] string Service,
    [Required, StringLength(2000, MinimumLength = 10)] string Scope,
    [Range(typeof(decimal), "0.01", "1000000000")] decimal? Amount = null,
    [Required, RegularExpression("^(INR|USD|AED|EUR|GBP)$")] string Currency = "INR",
    [StringLength(200)] string? Timeline = null, [StringLength(1000)] string? Terms = null,
    bool AllowExternalProcessing = false);

[Authorize, ApiController, Route("api/sales")]
public class SalesController(AppDbContext db, LocalAgentClient agent) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private IQueryable<Lead> Visible() => CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, UserId);
    private IQueryable<Lead> Details() => Visible().Include(l => l.Business).ThenInclude(b => b.WebsiteAnalysis);
    private async Task<(SalesCandidate[] Items, int Total, int Evaluated)> Candidates(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var opted = WorkbenchContext.OptedLeadIds(db, CompanyContext.ResolveCompany(User, Request));
        var query = Details().Where(l => l.Status >= LeadStatus.New && l.Status <= LeadStatus.Negotiation && (l.ReminderDate == null || l.ReminderDate <= now) && !opted.Contains(l.Id));
        var total = await query.CountAsync(ct);
        var leads = await query.OrderByDescending(l => l.ReminderDate != null).ThenBy(l => l.ReminderDate).ThenBy(l => l.UpdatedAt ?? l.CreatedAt).Take(1000).ToListAsync(ct);
        return (SalesWorkspace.Rank(leads, now, 10), total, leads.Count);
    }
    [HttpGet("shortlist")]
    public async Task<IActionResult> Shortlist(CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var list = await Candidates(ct);
        return Ok(new { generatedAt = DateTime.UtcNow, list.Items, totalEligibleBeforeExclusions = list.Total, evaluated = list.Evaluated,
            mode = "saved-facts-ranking", reviewRequired = true, outreachSent = false, crmChanged = false,
            note = "Up to 10 suggestions from up to 1,000 accessible open leads. Due reminders come first. Future reminders, closed leads, demo listings and recorded opt-outs are excluded. Priority points are rules, not purchase probabilities." });
    }
    [HttpPost("shortlist/brief"), EnableRateLimiting("assistant")]
    public async Task<IActionResult> Brief(SalesBriefInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!input.AllowExternalProcessing) return BadRequest(new { message = "Opt in to sending the shortlist evidence to Gemini before requesting an AI briefing." });
        var list = await Candidates(ct);
        if (list.Items.Length == 0) return BadRequest(new { message = "No eligible leads are available for a briefing." });
        var company = CompanyCatalog.DisplayName(CompanyContext.ResolveCompany(User, Request));
        return await Enhance("shortlist", company, list.Items.Select(l => l.Evidence).ToArray(), "Summarize this fixed shortlist. Do not change rankings or create CRM tasks.", null, ct);
    }
    [HttpPost("follow-up"), EnableRateLimiting("sales-drafts")]
    public async Task<IActionResult> FollowUp(SalesFollowUpInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        var lead = await Details().FirstOrDefaultAsync(l => l.Id == input.LeadId, ct);
        if (lead == null) return NotFound(new { message = "Lead not found." });
        if (lead.Status is LeadStatus.Won or LeadStatus.Lost || await WorkbenchContext.HasOptOut(db, lead, ct) || lead.Business.IsDemo)
            return Conflict(new { message = "This lead is closed, a demo listing, or has a recorded opt-out. No follow-up was prepared." });
        var draft = SalesWorkspace.FollowUp(lead);
        return input.AllowExternalProcessing ? await Enhance("follow-up", draft.CompanyName, draft.Sources,
            $"Stage: {SalesWorkspace.Stage(lead)}. Base draft: {draft.Body}", draft, ct) : Ok(new { draft, ai = (AgentSalesResult?)null });
    }
    [HttpPost("proposal"), EnableRateLimiting("sales-drafts")]
    public async Task<IActionResult> Proposal(SalesProposalInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized();
        if (!SalesWorkspace.Services.Contains(input.Service)) return BadRequest(new { message = "Choose one of the agency's listed services." });
        if (string.IsNullOrWhiteSpace(input.Scope) || input.Scope.Trim().Length < 10) return BadRequest(new { message = "Enter at least 10 characters of reviewed proposal scope." });
        var lead = await Details().FirstOrDefaultAsync(l => l.Id == input.LeadId, ct);
        if (lead == null) return NotFound(new { message = "Lead not found." });
        if (lead.Status is LeadStatus.Won or LeadStatus.Lost || await WorkbenchContext.HasOptOut(db, lead, ct) || lead.Business.IsDemo)
            return Conflict(new { message = "This lead is closed, a demo listing, or has a recorded opt-out. Review it in CRM first." });
        var draft = SalesWorkspace.Proposal(lead, input.Service, input.Scope, input.Amount, input.Currency, input.Timeline, input.Terms);
        return input.AllowExternalProcessing ? await Enhance("proposal", draft.CompanyName, draft.Sources,
            draft.Body, draft, ct) : Ok(new { draft, ai = (AgentSalesResult?)null });
    }
    private async Task<IActionResult> Enhance(string task, string company, SalesEvidence[] sources, string inputs, SalesDraft? draft, CancellationToken ct)
    {
        try {
            var documents = sources.Select(s => new AgentRagDocument(s.Id, s.Title, SalesWorkspace.Clip(s.Text, 900))).ToList();
            if (task != "shortlist") {
                var companySlug = CompanyContext.ResolveCompany(User, Request);
                documents.AddRange(await WorkbenchContext.Knowledge(db, companySlug, inputs, 3, ct, User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User) ? null : UserId));
                documents = documents.Take(10).ToList();
            }
            var ai = await agent.GenerateSalesDraftAsync(new(task, company, documents, inputs), ct);
            return Ok(new { draft, ai, sources = documents, reviewRequired = true, outreachSent = false, crmChanged = false });
        } catch (AgentRagException error) {
            // Keep the usable, exact-terms draft when the optional AI service is unavailable.
            if (draft != null) return Ok(new { draft, ai = (AgentSalesResult?)null, warning = error.Message });
            return StatusCode(error.StatusCode, new { message = error.Message });
        }
    }
}
