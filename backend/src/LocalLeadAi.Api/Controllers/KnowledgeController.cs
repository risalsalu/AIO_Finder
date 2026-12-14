using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;
public sealed record KnowledgeInput([Required, StringLength(180)] string Title, [Required, StringLength(30)] string Category,
    [Required, StringLength(12000, MinimumLength = 10)] string Content, [StringLength(500)] string? SourceUrl = null, int? Version = null);

[Authorize, ApiController, Route("api/knowledge")]
public class KnowledgeController(AppDbContext db) : ControllerBase
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private string Company => CompanyContext.ResolveCompany(User, Request);
    private IQueryable<CompanyKnowledge> Visible() => db.CompanyKnowledge.Where(k => k.CompanySlug == Company && (User.IsInRole("Admin") || CompanyContext.HasCompanyClaim(User) || k.CreatedById == UserId));
    private void Record(CompanyKnowledge k) => db.KnowledgeRevisions.Add(new() { KnowledgeId = k.Id, Version = k.Version, Title = k.Title, Content = k.Content, Status = k.Status, ActorId = UserId });
    [HttpGet("{id:guid}/history")]
    public async Task<IActionResult> History(Guid id, CancellationToken ct) => !await Visible().AnyAsync(k => k.Id == id, ct) ? NotFound() : Ok(await db.KnowledgeRevisions.AsNoTracking().Where(r => r.KnowledgeId == id).OrderByDescending(r => r.Version).ToListAsync(ct));
    private static bool Valid(KnowledgeInput i) => new[] { "services", "pricing", "portfolio", "terms", "faq", "playbook" }.Contains(i.Category) && !string.IsNullOrWhiteSpace(i.Title) && (i.Content?.Trim().Length ?? 0) >= 10 &&
        (string.IsNullOrWhiteSpace(i.SourceUrl) || (Uri.TryCreate(i.SourceUrl, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"));
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => UserId == Guid.Empty ? Unauthorized() : Ok(new { companyName = CompanyCatalog.DisplayName(Company), canApprove = User.IsInRole("Admin"), items = await Visible().AsNoTracking().OrderByDescending(k => k.UpdatedAt ?? k.CreatedAt).Take(200).ToListAsync(ct) });
    [HttpPost]
    public async Task<IActionResult> Create(KnowledgeInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized(); if (!Valid(input)) return BadRequest(new { message = "Add a title, supported category, at least 10 characters of actual company knowledge, and an optional HTTP reference URL. URLs are not fetched." });
        var k = new CompanyKnowledge { CompanySlug = Company, Title = input.Title.Trim(), Category = input.Category, Content = input.Content.Trim(), SourceUrl = input.SourceUrl, CreatedById = UserId };
        db.CompanyKnowledge.Add(k); Record(k); await db.SaveChangesAsync(ct); return Ok(k);
    }
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, KnowledgeInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized(); if (!Valid(input)) return BadRequest();
        var k = await Visible().FirstOrDefaultAsync(k => k.Id == id, ct); if (k == null) return NotFound();
        if (k.Version != input.Version) return Conflict(new { message = "Knowledge entry changed. Refresh before editing." });
        k.Title = input.Title.Trim(); k.Content = input.Content.Trim(); k.Category = input.Category; k.SourceUrl = input.SourceUrl;
        k.Status = "Draft"; k.ApprovedAt = null; k.ApprovedById = null; k.Version++; k.UpdatedAt = DateTime.UtcNow;
        Record(k);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Conflict(); } return Ok(k);
    }
    [Authorize(Roles = "Admin"), HttpPost("{id:guid}/{decision}")]
    public async Task<IActionResult> Approve(Guid id, string decision, ReviewDecisionInput input, CancellationToken ct)
    {
        if (UserId == Guid.Empty) return Unauthorized(); if (!User.IsInRole("Admin")) return Forbid(); if (decision is not ("approve" or "withdraw")) return BadRequest();
        var k = await Visible().FirstOrDefaultAsync(k => k.Id == id, ct); if (k == null) return NotFound();
        if (k.Version != input.Version) return Conflict(); k.Status = decision == "approve" ? "Approved" : "Draft";
        k.ApprovedById = decision == "approve" ? UserId : null; k.ApprovedAt = decision == "approve" ? DateTime.UtcNow : null; k.Version++; k.UpdatedAt = DateTime.UtcNow;
        Record(k);
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Conflict(); } return Ok(k);
    }
}
