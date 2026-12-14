using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;

namespace LocalLeadAi.UnitTests;

public class WebsiteContactReviewTests
{
    private sealed class Handler(AgentContactResult result) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("/v1/contacts/check", request.RequestUri!.AbsolutePath);
            var text = await request.Content!.ReadAsStringAsync(ct);
            Assert.DoesNotContain("Private CRM notes", text);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result) };
        }
    }
    private static DefaultHttpContext Context() => new() { User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "User"), new Claim("company", "neoriz")
    }, "Test")) };

    [Theory]
    [InlineData("Conflict", false)]
    [InlineData("ClosedEvidence", true)]
    [InlineData("WebsiteMatched", false)]
    public async Task AgentEvidenceNeedsApprovalAndSeparateApply(string state, bool closed)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var lead = new Lead { CompanySlug = "neoriz", Notes = "Private CRM notes", Business = new Business { Name = "Example Stay", City = "Alappuzha", Phone = "+918148340688" } };
        db.Leads.Add(lead); await db.SaveChangesAsync();
        var published = state == "WebsiteMatched" ? "+918148340688" : "+916381591646";
        var response = new AgentContactResult(lead.BusinessId, state, [published], true, closed, [new("https://example.test/contact", "Example Stay Alappuzha phone link")], DateTime.UtcNow, "official-website-evidence");
        // BusinessId is populated by EF relationship fixup.
        response = response with { BusinessId = lead.Business.Id };
        var agent = new LocalAgentClient(new HttpClient(new Handler(response)), Options.Create(new LocalAgentOptions { Enabled = true, BaseUrl = "http://127.0.0.1:8001/", ApiKey = new string('k',40) }), new ConfigurationBuilder().Build());
        var context = Context();
        var c = new LeadController(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>(), db) { ControllerContext = new() { HttpContext = context } };
        Assert.IsType<OkObjectResult>(await c.CheckOfficialWebsite(lead.Id, new("https://example.test/", true), db, agent, default));
        Assert.Equal("+918148340688", lead.Business.Phone);
        Assert.Null(lead.Business.BusinessStatus);
        Assert.Single(db.ReviewDrafts); Assert.Single(db.ReviewRevisions);
        Assert.All(db.ReviewRevisions, revision => Assert.True(revision.Action.Length <= 40));
        Assert.IsType<OkObjectResult>(await c.CheckOfficialWebsite(lead.Id, new("https://example.test/", true), db, agent, default));
        Assert.Single(db.ReviewDrafts);
        var draft = await db.ReviewDrafts.SingleAsync();
        var reviews = new ReviewController(db) { ControllerContext = new() { HttpContext = context } };
        Assert.IsType<ConflictObjectResult>(await reviews.Decide(draft.Id, "apply", new(draft.Version), default));
        await reviews.Decide(draft.Id, "approve", new(draft.Version), default);
        Assert.Equal("+918148340688", lead.Business.Phone);
        Assert.IsType<OkObjectResult>(await reviews.Decide(draft.Id, "apply", new(draft.Version), default));
        Assert.Equal(closed ? "CLOSED_PERMANENTLY" : null, lead.Business.BusinessStatus);
        Assert.Equal(state == "Conflict" ? published : "+918148340688", lead.Business.Phone);
        Assert.Equal("Private CRM notes", lead.Notes);
        Assert.Equal("Applied", draft.Status);
        Assert.IsType<ConflictObjectResult>(await reviews.Decide(draft.Id, "apply", new(draft.Version), default));
    }

    [Fact]
    public async Task StaleContactCannotBeRebasedByEditingProse()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var lead = new Lead { CompanySlug = "neoriz", Business = new Business { Name = "Stay", Phone = "+918148340688" } };
        db.Leads.Add(lead); await db.SaveChangesAsync();
        var context = Context();
        var draft = new ReviewDraft { CompanySlug = "neoriz", LeadId = lead.Id, Kind = "contact-change", Title = "Review", Body = "Evidence", CreatedById = Guid.Parse(context.User.FindFirst(ClaimTypes.NameIdentifier)!.Value), LeadFingerprint = ReviewController.Fingerprint(lead), PayloadJson = JsonSerializer.Serialize(new WebsiteContactProposal("+916381591646", false, "https://example.test/", DateTime.UtcNow, "Conflict")) };
        db.ReviewDrafts.Add(draft); await db.SaveChangesAsync();
        var reviews = new ReviewController(db) { ControllerContext = new() { HttpContext = context } };
        await reviews.Decide(draft.Id, "approve", new(draft.Version), default);
        lead.Business.Phone = "+919000000000"; await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await reviews.Decide(draft.Id, "apply", new(draft.Version), default));
        Assert.IsType<ConflictObjectResult>(await reviews.Edit(draft.Id, new(draft.Version, "Edited", "New prose"), default));
        Assert.Equal("+919000000000", lead.Business.Phone);
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim("company", "emblingo") }, "test"));
        Assert.IsType<NotFoundResult>(await reviews.Detail(draft.Id, default));
    }
}
