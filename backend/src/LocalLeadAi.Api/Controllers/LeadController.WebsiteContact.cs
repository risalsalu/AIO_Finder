using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public record WebsiteContactRequest([Required, StringLength(2048)] string Website, bool ConfirmOfficialWebsite = false);
public record WebsiteContactProposal(string? Phone, bool PermanentlyClosed, string Website, DateTime CheckedAt, string State);
public record ContactReviewReceipt(AgentContactResult Result, Guid ReviewId, string ReviewStatus, bool CrmChanged = false, bool OutreachSent = false);

public partial class LeadController
{
    [HttpPost("{id}/check-official-website")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("discovery")]
    public async Task<IActionResult> CheckOfficialWebsite(Guid id, WebsiteContactRequest request,
        [FromServices] AppDbContext db, [FromServices] LocalAgentClient agent, CancellationToken ct)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null || !CanAccessLead(lead)) return NotFound();
        if (!request.ConfirmOfficialWebsite || !Uri.TryCreate(request.Website, UriKind.Absolute, out var website) || website.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(website.UserInfo))
            return BadRequest(new { message = "Provide the official business website and confirm its identity. Directory or social-profile URLs are not official website evidence." });
        if (string.IsNullOrWhiteSpace(lead.Business.City)) return BadRequest(new { message = "Add the business city before checking its name and location on the official website." });
        var host = website.Host.ToLowerInvariant();
        if (new[] { "google.com", "facebook.com", "instagram.com", "booking.com", "tripadvisor.com", "justdial.com", "mapcarta.com", "openstreetmap.org" }.Any(d => host == d || host.EndsWith("." + d)))
            return BadRequest(new { message = "Use the business's own website, not a directory or social profile." });
        AgentContactResult result;
        try { result = await agent.CheckContactAsync(lead.Business, website.AbsoluteUri, ct); }
        catch (AgentRagException error) { return StatusCode(error.StatusCode, new { message = error.Message }); }
        return Ok(await QueueContactReview(db, lead, result, website.AbsoluteUri, CompanyContext.ResolveCompany(User, Request), GetCurrentUserId()!.Value, ct));
    }

    public static async Task<ContactReviewReceipt> QueueContactReview(AppDbContext db, Lead lead, AgentContactResult result, string website, string company, Guid actor, CancellationToken ct)
    {
        var proposedPhone = result.State == "Conflict" && result.Phones.Length == 1 ? result.Phones[0] : result.State == "WebsiteMatched" ? lead.Business.Phone : null;
        if (result.State == "WebsiteMatched" && !result.Phones.Any(p => BusinessQuality.PhonesMatch(p, lead.Business.Phone)))
            throw new InvalidOperationException("The phone evidence did not match the saved number. No change was proposed.");
        var proposal = new WebsiteContactProposal(proposedPhone, result.State == "ClosedEvidence", website, result.CheckedAt, result.State);
        var fingerprint = ReviewController.Fingerprint(lead);
        var evidence = $"Official website candidate: {website}\nDiscovery: {result.DiscoveryStatus ?? "Manual official website check"}\nLimitation: {result.Limitation ?? "None reported"}\n" + string.Join("\n", result.Evidence.Select(e => $"Source: {e.SourceUrl}\n{e.Excerpt}"));
        if (result.DiscoverySources?.Length > 0) evidence += "\nSearch references (not phone verification):\n" + string.Join("\n", result.DiscoverySources);
        var body = $"Official website check for {lead.Business.Name}\nResult: {result.State}\nSaved phone: {lead.Business.Phone ?? "Not recorded"}\nPublished phone(s): {string.Join(", ", result.Phones)}\nName and city matched: {result.IdentityMatched}\nClosure wording detected: {result.ClosureDetected}\nChecked UTC: {result.CheckedAt:O}\n\n{evidence}\n\nWebsite evidence does not prove phone ownership or current operation. Review the source before approval. Approval alone changes nothing; Apply is separate.";
        if (result.Evidence.Length == 0) body += "\nNo matching business name/city or published phone could be established. No phone/status update is available.";
        var kind = result.State == "ClosedEvidence" || result.State == "WebsiteMatched" || proposedPhone != null ? "contact-change" : "data-quality";
        var payload = kind == "contact-change" ? JsonSerializer.Serialize(proposal) : null;
        var existing = await db.ReviewDrafts.Where(d => d.LeadId == lead.Id && d.CompanySlug == company && d.Kind == kind && d.LeadFingerprint == fingerprint && (d.Status == "Pending" || d.Status == "Approved") && d.CreatedAt > DateTime.UtcNow.AddDays(-1)).ToListAsync(ct);
        var draft = existing.FirstOrDefault(d => d.Body.Contains("Official website check for ") && (string.IsNullOrEmpty(website) || d.Body.Contains(website)) && d.Body.Contains($"Result: {result.State}"));
        if (draft == null)
        {
            draft = new ReviewDraft { CompanySlug = company, LeadId = lead.Id, Kind = kind, Title = $"Website phone review: {lead.Business.Name}"[..Math.Min(180, $"Website phone review: {lead.Business.Name}".Length)], Body = body,
                PayloadJson = payload, LeadFingerprint = fingerprint, CreatedById = actor,
                SourcesJson = JsonSerializer.Serialize(result.Evidence.Select(e => new { Id = Guid.NewGuid(), Title = "Official website evidence", Text = e.SourceUrl + "\n" + e.Excerpt })) };
            db.ReviewDrafts.Add(draft);
            db.ReviewRevisions.Add(new() { DraftId = draft.Id, Version = draft.Version, Title = draft.Title, Body = draft.Body, PayloadJson = payload, Status = "Pending", ActorId = draft.CreatedById, Action = "Agent website check queued" });
        }
        var cacheKey = $"contact-verification:{lead.BusinessId}";
        var cache = await db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == cacheKey, ct);
        if (cache == null) { cache = new ApiCache { CacheKey = cacheKey }; db.ApiCaches.Add(cache); }
        var state = result.State == "Conflict" ? "Conflict" : "Unconfirmed";
        ContactVerification? previous = null;
        try { if (!string.IsNullOrEmpty(cache.ResponseJson)) previous = JsonSerializer.Deserialize<ContactVerification>(cache.ResponseJson); } catch (JsonException) { }
        // A failed or inconclusive website check must not erase an unresolved conflict.
        if (previous?.State is not ("Conflict" or "Closed") || previous.CheckedPhone != lead.Business.Phone || result.State == "Conflict")
        {
            cache.ResponseJson = JsonSerializer.Serialize(new ContactVerification(state, $"Agent website check: {result.State}. Evidence sent for review; no phone/status changed.", proposedPhone, string.IsNullOrEmpty(website) ? null : website, DateTime.UtcNow, lead.Business.Phone));
            cache.ExpiresAt = DateTime.UtcNow.AddDays(1);
        }
        await db.SaveChangesAsync(ct);
        return new(result, draft.Id, draft.Status);
    }
}
