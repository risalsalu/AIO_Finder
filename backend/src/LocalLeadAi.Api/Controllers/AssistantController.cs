using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public sealed record AssistantRequest(
    [Required, StringLength(1000, MinimumLength = 3)] string Question,
    bool AllowExternalProcessing, Guid? LeadId = null);
public sealed record LeadPitchInput([Required] Guid LeadId, string? CompanyName = null);
public sealed record SummarizeNotesInput([Required] Guid LeadId, [Required, StringLength(2000, MinimumLength = 3)] string Notes);
public sealed record ParseSearchInput([Required, StringLength(400, MinimumLength = 3)] string Query);

[Authorize]
[ApiController]
[Route("api/assistant")]
public class AssistantController(AppDbContext db, LocalAgentClient agent) : ControllerBase
{
    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken) =>
        Ok(await agent.GetRagStatusAsync(cancellationToken));

    [HttpPost("ask")]
    [EnableRateLimiting("assistant")]
    public async Task<IActionResult> Ask(AssistantRequest request, CancellationToken cancellationToken)
    {
        if (!request.AllowExternalProcessing)
            return BadRequest(new { message = "Consent is required: the question and retrieved CRM snippets will be sent to Google Gemini." });
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        var query = CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, userId);
        if (request.LeadId.HasValue) query = query.Where(lead => lead.Id == request.LeadId.Value);
        // Bound note/SEO text in SQL before materialization, not after loading large records.
        var leads = await query.OrderByDescending(lead => lead.UpdatedAt ?? lead.CreatedAt).Take(200)
            .Select(lead => new Lead
            {
                Id = lead.Id, Status = lead.Status,
                Notes = lead.Notes != null && lead.Notes.Length > 180 ? lead.Notes.Substring(0, 180) : lead.Notes,
                Tags = lead.Tags != null && lead.Tags.Length > 60 ? lead.Tags.Substring(0, 60) : lead.Tags,
                Business = new Business
                {
                    Name = lead.Business.Name, Category = lead.Business.Category, City = lead.Business.City,
                    Website = lead.Business.Website,
                    WebsiteAnalysis = lead.Business.WebsiteAnalysis == null ? null : new WebsiteAnalysis
                    {
                        AnalyzedAt = lead.Business.WebsiteAnalysis.AnalyzedAt,
                        HasHttps = lead.Business.WebsiteAnalysis.HasHttps, Responsive = lead.Business.WebsiteAnalysis.Responsive,
                        PageSpeedScore = lead.Business.WebsiteAnalysis.PageSpeedScore,
                        SeoTitle = lead.Business.WebsiteAnalysis.SeoTitle != null && lead.Business.WebsiteAnalysis.SeoTitle.Length > 70
                            ? lead.Business.WebsiteAnalysis.SeoTitle.Substring(0, 70) : lead.Business.WebsiteAnalysis.SeoTitle,
                    },
                    LeadScore = lead.Business.LeadScore == null ? null : new LeadScore
                    { FinalScore = lead.Business.LeadScore.FinalScore, CalculatedAt = lead.Business.LeadScore.CalculatedAt },
                },
            }).ToListAsync(cancellationToken);
        if (request.LeadId.HasValue && leads.Count == 0) return NotFound(new { message = "Lead not found." });
        var documents = SelectEvidence(leads, request.Question);
        if (documents.Count == 0)
            return Ok(new AgentRagAnswer("No accessible CRM leads were found. Import leads and run their audits first.", [], null, [], null));
        try
        {
            return Ok(await agent.AskRagAsync(request.Question, documents, cancellationToken));
        }
        catch (AgentRagException error)
        {
            return StatusCode(error.StatusCode, new { message = error.Message });
        }
    }

    [HttpPost("lead-pitch")]
    [EnableRateLimiting("assistant")]
    public async Task<IActionResult> LeadPitch(LeadPitchInput input, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        var lead = await CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, userId)
            .Where(l => l.Id == input.LeadId)
            .Select(l => new
            {
                l.Notes,
                BusinessName = l.Business.Name,
                l.Business.Category,
                l.Business.City,
                l.Business.Website,
                HasHttps = l.Business.WebsiteAnalysis != null && l.Business.WebsiteAnalysis.HasHttps,
                MobileFriendly = l.Business.WebsiteAnalysis != null && l.Business.WebsiteAnalysis.MobileFriendly,
                TechStack = l.Business.WebsiteAnalysis != null ? l.Business.WebsiteAnalysis.DetectedTechStack : null,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (lead is null) return NotFound(new { message = "Lead not found." });
        try
        {
            var payload = new AgentLeadPitchRequest(
                string.IsNullOrWhiteSpace(input.CompanyName) ? "Our IT & Digital Agency" : input.CompanyName.Trim(),
                Clip(lead.BusinessName, 180),
                Clip(lead.Category, 120),
                lead.City,
                lead.Website,
                lead.HasHttps,
                lead.MobileFriendly,
                lead.TechStack,
                lead.Notes != null && lead.Notes.Length > 800 ? lead.Notes[..800] : lead.Notes);
            return Ok(await agent.GenerateLeadPitchAsync(payload, cancellationToken));
        }
        catch (AgentRagException error)
        {
            return StatusCode(error.StatusCode, new { message = error.Message });
        }
    }

    [HttpPost("summarize-notes")]
    [EnableRateLimiting("assistant")]
    public async Task<IActionResult> SummarizeNotes(SummarizeNotesInput input, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
        var lead = await CompanyContext.FilterLeads(db.Leads.AsNoTracking(), User, Request, userId)
            .Where(l => l.Id == input.LeadId)
            .Select(l => new { l.Status, BusinessName = l.Business.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (lead is null) return NotFound(new { message = "Lead not found." });
        try
        {
            var payload = new AgentSummarizeNotesRequest(Clip(lead.BusinessName, 180), lead.Status.ToString(), input.Notes.Trim());
            return Ok(await agent.SummarizeNotesAsync(payload, cancellationToken));
        }
        catch (AgentRagException error)
        {
            return StatusCode(error.StatusCode, new { message = error.Message });
        }
    }

    [HttpPost("parse-search")]
    [EnableRateLimiting("assistant")]
    public async Task<IActionResult> ParseSearch(ParseSearchInput input, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await agent.ParseSearchAsync(new AgentParseSearchRequest(input.Query.Trim()), cancellationToken));
        }
        catch (AgentRagException error)
        {
            return StatusCode(error.StatusCode, new { message = error.Message });
        }
    }

    // Access control precedes retrieval. Only caller-visible rows enter the candidate set.
    public static List<AgentRagDocument> SelectEvidence(IEnumerable<Lead> leads, string question)
    {
        var words = Regex.Matches(question.ToLowerInvariant(), @"\w+").Select(match => match.Value)
            .Where(word => word.Length > 2).ToHashSet();
        return leads.Select(lead =>
        {
            var business = lead.Business;
            var audit = business.WebsiteAnalysis;
            var score = business.LeadScore;
            var text = $"Lead: {Clip(business.Name, 100)}; category: {Clip(business.Category, 70)}; city: {Clip(business.City, 70)}; " +
                $"pipeline: {lead.Status}; website: {Clip(business.Website, 120)}; " +
                (score == null ? "Opportunity score: not measured. " : $"Saved opportunity score: {score.FinalScore.ToString(CultureInfo.InvariantCulture)}; scored UTC: {score.CalculatedAt:O}. ") +
                (audit == null ? "Website audit: not measured. " : $"Saved audit UTC: {audit.AnalyzedAt:O}; HTTPS: {audit.HasHttps}; viewport signal: {audit.Responsive}; PageSpeed: {(audit.PageSpeedScore.HasValue ? audit.PageSpeedScore.Value.ToString(CultureInfo.InvariantCulture) : "not measured")}; SEO title: {Clip(audit.SeoTitle, 70)}. ") +
                $"Notes: {Clip(lead.Notes, 180)}; tags: {Clip(lead.Tags, 60)}.";
            var document = new AgentRagDocument(lead.Id, Clip(business.Name, 100), Clip(text, 900));
            var relevance = words.Count(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            return (document, relevance);
        }).OrderByDescending(item => item.relevance).Take(12).Select(item => item.document).ToList();
    }

    private static string Clip(string? value, int limit) => string.IsNullOrWhiteSpace(value) ? "Not provided" : value[..Math.Min(value.Length, limit)];
}
