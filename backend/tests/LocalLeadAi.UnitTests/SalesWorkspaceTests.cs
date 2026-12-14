using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Api.Services;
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

public class SalesWorkspaceTests
{
    private sealed class Handler(bool invalidCitation = false, bool unavailable = false) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public List<Guid> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Sent.AddRange(body.RootElement.GetProperty("documents").EnumerateArray().Select(d => d.GetProperty("id").GetGuid()));
            return unavailable ? new(HttpStatusCode.ServiceUnavailable) : new(HttpStatusCode.OK) { Content = JsonContent.Create(new AgentSalesResult("Grounded cover note", "Review the saved notes.", "Friendly optional wording", [invalidCitation ? Guid.NewGuid() : Sent[0]], "test-model")) };
        }
    }
    private static AppDbContext Database() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static SalesController Controller(AppDbContext db, Guid userId, Handler handler, string company = "neoriz") => new(db,
        new LocalAgentClient(new HttpClient(handler), Options.Create(new LocalAgentOptions { Enabled = true, ApiKey = new string('x', 40) }), new ConfigurationBuilder().Build())) {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "User"), new Claim("company", company)
        }, "test")) } }
    };
    private static Lead Lead(string company = "neoriz", LeadStatus status = LeadStatus.Contacted) => new() {
        CompanySlug = company, Status = status, Notes = "Owner asked about booking enquiries; call next week.",
        Business = new Business { Name = "Saved clinic", Category = "clinic", City = "Kochi", Website = "https://example.com" }
    };
    [Fact]
    public void ShortlistPrioritizesDueAndExcludesFutureClosedAndOptedOutLeads()
    {
        var now = DateTime.UtcNow; var due = Lead(); due.ReminderDate = now.AddHours(-1);
        var newLead = Lead(status: LeadStatus.New); newLead.Business.Website = null;
        var future = Lead(); future.ReminderDate = now.AddDays(1);
        var closed = Lead(status: LeadStatus.Won);
        var optout = Lead(); optout.Notes = "Please do not contact this owner.";
        var ranked = SalesWorkspace.Rank([newLead, future, closed, optout, due], now, 10);
        Assert.Equal(2, ranked.Length); Assert.Equal(due.Id, ranked[0].Id);
        Assert.Contains(ranked[0].Reasons, r => r.Contains("due"));
        Assert.DoesNotContain(ranked.SelectMany(r => r.Reasons), r => r.Contains("not mobile"));
    }
    [Theory]
    [InlineData("neoriz", "Neoriz Solutions")]
    [InlineData("emblingo", "Emblingo Technologies")]
    public async Task DraftsAreBrandedReviewOnlyAndNeverChangeCrm(string company, string name)
    {
        using var db = Database(); var lead = Lead(company); db.Leads.Add(lead); await db.SaveChangesAsync();
        var before = JsonSerializer.Serialize(lead); var handler = new Handler(); var controller = Controller(db, Guid.NewGuid(), handler, company);
        var follow = Assert.IsType<OkObjectResult>(await controller.FollowUp(new(lead.Id), default));
        var followJson = JsonSerializer.SerializeToElement(follow.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains(name, followJson.GetProperty("draft").GetProperty("body").GetString());
        Assert.False(followJson.GetProperty("draft").GetProperty("outreachSent").GetBoolean());
        var proposal = Assert.IsType<OkObjectResult>(await controller.Proposal(new(lead.Id, "Website Development", "Five reviewed service pages", 12345, "INR", "After client approval", "Reviewed payment terms"), default));
        var body = JsonSerializer.SerializeToElement(proposal.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)).GetProperty("draft").GetProperty("body").GetString()!;
        Assert.Contains(name, body); Assert.Contains("INR 12345", body); Assert.Contains("Five reviewed service pages", body);
        Assert.Contains("After client approval", body); Assert.Contains("Reviewed payment terms", body);
        Assert.Equal(before, JsonSerializer.Serialize(lead)); Assert.Empty(db.ChangeTracker.Entries().Where(e => e.State == EntityState.Modified)); Assert.Equal(0, handler.Calls);
    }
    [Fact]
    public async Task ConsentAndScopePrecedeExternalCallsAndTenantCannotBeSpoofed()
    {
        using var db = Database(); var own = Lead(); var foreign = Lead("emblingo"); db.Leads.AddRange(own, foreign); await db.SaveChangesAsync();
        var handler = new Handler(); var controller = Controller(db, Guid.NewGuid(), handler);
        controller.Request.Headers[CompanyContext.HeaderName] = "emblingo";
        Assert.IsType<BadRequestObjectResult>(await controller.Brief(new(false), default));
        Assert.IsType<NotFoundObjectResult>(await controller.FollowUp(new(foreign.Id, true), default));
        Assert.IsType<NotFoundObjectResult>(await controller.Proposal(new(foreign.Id, "Website Development", "Reviewed scope here", AllowExternalProcessing: true), default));
        Assert.Equal(0, handler.Calls);
        var brief = Assert.IsType<OkObjectResult>(await controller.Brief(new(true), default));
        Assert.NotNull(brief.Value); Assert.Equal(new[] { own.Id }, handler.Sent);
    }
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task InvalidEvidenceOrUnavailableAiKeepsExactProposalTerms(bool invalid, bool unavailable)
    {
        using var db = Database(); var lead = Lead(); db.Leads.Add(lead); await db.SaveChangesAsync();
        var controller = Controller(db, Guid.NewGuid(), new Handler(invalid, unavailable));
        var result = Assert.IsType<OkObjectResult>(await controller.Proposal(new(lead.Id, "Website Development", "Exact scope entered by reviewer", AllowExternalProcessing: true), default));
        var json = JsonSerializer.SerializeToElement(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("ai").ValueKind);
        Assert.Contains("Not quoted", json.GetProperty("draft").GetProperty("body").GetString());
        Assert.True(json.TryGetProperty("warning", out _));
    }
    [Fact]
    public async Task OptOutStopsFollowUpAndBlankScopeIsRejected()
    {
        using var db = Database(); var lead = Lead(); lead.Notes = "Not interested. Do not contact."; db.Leads.Add(lead); await db.SaveChangesAsync();
        var handler = new Handler(); var controller = Controller(db, Guid.NewGuid(), handler);
        Assert.IsType<ConflictObjectResult>(await controller.FollowUp(new(lead.Id, true), default));
        Assert.IsType<BadRequestObjectResult>(await controller.Proposal(new(lead.Id, "Website Development", "              "), default));
        Assert.Equal(0, handler.Calls);
    }
}
