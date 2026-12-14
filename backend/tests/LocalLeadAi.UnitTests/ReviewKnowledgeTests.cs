using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace LocalLeadAi.UnitTests;
public class ReviewKnowledgeTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static T User<T>(T c, string company = "neoriz", bool admin = false) where T : ControllerBase
    {
        c.ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, admin ? "Admin" : "User"), new Claim("company", admin ? "" : company)
        }, "test")) } }; c.Request.Headers["X-Company-Id"] = company; return c;
    }
    private static LocalAgentClient Agent() => new(new HttpClient(), Options.Create(new LocalAgentOptions()), new ConfigurationBuilder().Build());
    private static JsonElement Json(object? value) => JsonSerializer.SerializeToElement(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private static Lead AddLead(AppDbContext db, string company = "neoriz") { var l = new Lead { CompanySlug = company, Status = LeadStatus.Contacted, Notes = "Original notes", Business = new Business { Name = "Review test clinic", Category = "clinic" } }; db.Leads.Add(l); db.SaveChanges(); return l; }
    [Theory]
    [InlineData("neoriz")]
    [InlineData("emblingo")]
    public async Task KnowledgeNeedsApprovalAndEditWithdrawsIt(string company)
    {
        using var db = Db(); var k = User(new KnowledgeController(db), company); var work = User(new WorkbenchController(db, Agent()), company);
        var created = Assert.IsType<OkObjectResult>(await k.Create(new("Approved services", "services", "Only reviewed business facts are offered here."), default));
        var item = Assert.IsType<CompanyKnowledge>(created.Value);
        Assert.IsType<BadRequestObjectResult>(await work.Generate(new("knowledge", Input: "Which services?"), default));
        Assert.IsType<ForbidResult>(await k.Approve(item.Id, "approve", new(item.Version), default));
        var admin = User(new KnowledgeController(db), company, true);
        Assert.IsType<OkObjectResult>(await admin.Approve(item.Id, "approve", new(item.Version), default));
        var answer = Assert.IsType<OkObjectResult>(await work.Generate(new("knowledge", Input: "Which services?"), default));
        Assert.Contains("Only reviewed business facts", Json(answer.Value).GetProperty("body").GetString());
        Assert.IsType<OkObjectResult>(await k.Edit(item.Id, new("Updated services", "services", "Updated facts needing review again.", Version: item.Version), default));
        Assert.Equal("Draft", item.Status); Assert.Null(item.ApprovedAt);
        Assert.IsType<BadRequestObjectResult>(await work.Generate(new("knowledge", Input: "Which services?"), default));
        Assert.Equal(3, await db.KnowledgeRevisions.CountAsync());
    }
    [Fact]
    public async Task MessageApprovalNeverSendsOrChangesCrmAndEditingRequiresNewApproval()
    {
        using var db = Db(); var lead = AddLead(db); var c = User(new ReviewController(db));
        var result = Assert.IsType<OkObjectResult>(await c.Create(new("message", "Follow-up draft", "Friendly unsent follow-up", lead.Id), default));
        var id = Json(result.Value).GetProperty("draft").GetProperty("id").GetGuid(); var draft = await db.ReviewDrafts.FindAsync(id);
        Assert.IsType<OkObjectResult>(await c.Decide(id, "approve", new(draft!.Version), default));
        Assert.Equal("Original notes", lead.Notes); Assert.Equal(LeadStatus.Contacted, lead.Status); Assert.Empty(db.LeadTimelines);
        Assert.IsType<ConflictObjectResult>(await c.Decide(id, "apply", new(draft.Version), default));
        Assert.IsType<OkObjectResult>(await c.Edit(id, new(draft.Version, "Edited draft", "New wording for review"), default));
        Assert.Equal("Pending", draft.Status); Assert.Null(draft.ReviewedAt); Assert.Equal(3, await db.ReviewRevisions.CountAsync());
        Assert.IsType<ConflictObjectResult>(await c.Edit(id, new(1, "Stale title", "Stale body"), default));
    }
    [Fact]
    public async Task CrmRequiresSeparateApprovalAndExplicitApplyAndRejectsStaleLead()
    {
        using var db = Db(); var lead = AddLead(db); var c = User(new ReviewController(db));
        await c.Create(new("crm-change", "Proposed follow-up", "Replace notes after review", lead.Id, new(3, true, "Reviewed notes")), default);
        var draft = await db.ReviewDrafts.SingleAsync();
        Assert.IsType<ConflictObjectResult>(await c.Decide(draft.Id, "apply", new(draft.Version), default));
        await c.Decide(draft.Id, "approve", new(draft.Version), default); Assert.Equal("Original notes", lead.Notes);
        lead.Notes = "Newer CRM facts"; lead.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await c.Decide(draft.Id, "apply", new(draft.Version), default)); Assert.Equal("Newer CRM facts", lead.Notes);
        await c.Edit(draft.Id, new(draft.Version, draft.Title, "Reviewed current facts; apply intended notes"), default);
        await c.Decide(draft.Id, "approve", new(draft.Version), default);
        Assert.IsType<OkObjectResult>(await c.Decide(draft.Id, "apply", new(draft.Version), default));
        Assert.Equal("Reviewed notes", lead.Notes); Assert.Equal(LeadStatus.FollowUp, lead.Status);
        Assert.IsType<ConflictObjectResult>(await c.Decide(draft.Id, "apply", new(draft.Version), default));
        Assert.Single(db.LeadTimelines);
    }
    [Fact]
    public async Task CompanySpoofCannotReadReviewOrKnowledgeOrProvideForeignSource()
    {
        using var db = Db(); var lead = AddLead(db, "emblingo"); var owner = User(new ReviewController(db), "emblingo");
        await owner.Create(new("message", "Private draft", "Private Emblingo wording", lead.Id), default); var draft = await db.ReviewDrafts.SingleAsync();
        var attacker = User(new ReviewController(db)); attacker.Request.Headers["X-Company-Id"] = "emblingo";
        Assert.IsType<NotFoundResult>(await attacker.Detail(draft.Id, default));
        Assert.IsType<NotFoundResult>(await attacker.Decide(draft.Id, "approve", new(1), default));
        var knowledge = new CompanyKnowledge { CompanySlug = "emblingo", Title = "Private prices", Content = "Private approved terms", Status = "Approved" }; db.CompanyKnowledge.Add(knowledge); await db.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await attacker.Create(new("knowledge", "Forged source", "No cross-company source", KnowledgeIds: [knowledge.Id], KnowledgeVersions: new() { [knowledge.Id] = 1 }), default));
        var work = User(new WorkbenchController(db, Agent())); work.Request.Headers["X-Company-Id"] = "emblingo";
        Assert.IsType<BadRequestObjectResult>(await work.Generate(new("knowledge", Input: "Show prices"), default));
    }
    [Fact]
    public async Task ImportedConversationIsRecordedOnlyAfterApplyAndOptOutBlocksOutreach()
    {
        using var db = Db(); var lead = AddLead(db); var c = User(new ReviewController(db));
        await c.Create(new("interaction", "Actual inbound reply", "Please do not contact us again.", lead.Id, Interaction: new("whatsapp", "inbound", DateTime.UtcNow)), default);
        var draft = await db.ReviewDrafts.SingleAsync(); Assert.Empty(db.SalesInteractions);
        await c.Decide(draft.Id, "approve", new(draft.Version), default); Assert.Empty(db.SalesInteractions);
        await c.Decide(draft.Id, "apply", new(draft.Version), default); Assert.Single(db.SalesInteractions);
        var work = User(new WorkbenchController(db, Agent()));
        Assert.IsType<ConflictObjectResult>(await work.Generate(new("reply", lead.Id, "Draft a reply to this message"), default));
        Assert.IsType<ConflictObjectResult>(await User(new SalesController(db, Agent())).FollowUp(new(lead.Id), default));
        var shortlist = Assert.IsType<OkObjectResult>(await User(new SalesController(db, Agent())).Shortlist(default));
        Assert.Equal(0, Json(shortlist.Value).GetProperty("items").GetArrayLength());
    }
    [Fact]
    public async Task ChangedKnowledgeVersionCannotBeAttachedToOldDraft()
    {
        using var db = Db(); var k = new CompanyKnowledge { Title = "Service terms", Content = "Approved scope description", Status = "Approved", Version = 2 }; db.CompanyKnowledge.Add(k); await db.SaveChangesAsync();
        var c = User(new ReviewController(db));
        Assert.IsType<BadRequestObjectResult>(await c.Create(new("proposal", "Old source", "Proposal citing an old version", KnowledgeIds: [k.Id], KnowledgeVersions: new() { [k.Id] = 1 }), default));
        Assert.IsType<OkObjectResult>(await c.Create(new("proposal", "Current source", "Proposal citing current terms", KnowledgeIds: [k.Id], KnowledgeVersions: new() { [k.Id] = 2 }), default));
        Assert.Contains("approved version 2", (await db.ReviewDrafts.SingleAsync()).SourcesJson);
        k.Version = 3; k.Status = "Draft"; await db.SaveChangesAsync();
        var saved = await db.ReviewDrafts.SingleAsync();
        Assert.IsType<ConflictObjectResult>(await c.Decide(saved.Id, "approve", new(saved.Version), default));
    }
    [Fact]
    public async Task OnboardingNeedsWonAndForecastsRemainUnavailableWithoutValidatedHistory()
    {
        using var db = Db(); var lead = AddLead(db); var work = User(new WorkbenchController(db, Agent()));
        Assert.IsType<ConflictObjectResult>(await work.Generate(new("onboarding", lead.Id), default));
        lead.Status = LeadStatus.Won; await db.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await work.Generate(new("onboarding", lead.Id), default));
        var insights = Assert.IsType<OkObjectResult>(await work.Insights(default)); Assert.False(Json(insights.Value).GetProperty("forecasting").GetProperty("enabled").GetBoolean());
    }
}
