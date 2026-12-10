using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.UnitTests;

public class ProspectsTests
{
    private static AppDbContext Database() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static ProspectsController Controller(AppDbContext db, Guid user) => new(db) { ControllerContext = new() { HttpContext = new DefaultHttpContext {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, "User")], "test")) } } };
    private static Lead Lead(Guid owner) => new() { AssignedUserId = owner, Business = new Business { Name = "Real cafe", Category = "cafe" } };

    [Fact]
    public void MissingWebsiteAndCategoryNeverBecomeConfirmedNeed()
    {
        var scores = ProspectsController.Score(Lead(Guid.NewGuid()));
        Assert.All(scores, s => Assert.Equal("Low", s.Confidence));
        Assert.All(scores, s => Assert.True(s.Score < 60));
        Assert.Contains("not confirmed", scores.Single(s => s.Service == "Website").Evidence[0]);
    }

    [Fact]
    public void StaleAuditCannotRaiseRedesignScore()
    {
        var lead = Lead(Guid.NewGuid());
        lead.Business.Website = "https://example.com";
        lead.Business.WebsiteAnalysis = new() { AnalyzedAt = DateTime.UtcNow.AddDays(-100) };
        var stale = ProspectsController.Score(lead).Single(s => s.Service == "WebsiteRedesign");
        Assert.Equal(15, stale.Score);
        lead.Business.WebsiteAnalysis.AnalyzedAt = DateTime.UtcNow;
        Assert.True(ProspectsController.Score(lead).Single(s => s.Service == "WebsiteRedesign").Score > stale.Score);
    }

    [Fact]
    public async Task OwnershipAppliesToListsAndWrites()
    {
        using var db = Database();
        var owner = Guid.NewGuid();
        var visible = Lead(owner); var hidden = Lead(Guid.NewGuid());
        db.Leads.AddRange(visible, hidden); await db.SaveChangesAsync();
        var controller = Controller(db, owner);
        var result = Assert.IsType<OkObjectResult>(await controller.List());
        var json = JsonSerializer.Serialize(result.Value);
        Assert.Contains(visible.Id.ToString(), json);
        Assert.DoesNotContain(hidden.Id.ToString(), json);
        Assert.IsType<NotFoundResult>(await controller.Observe(hidden.Id, new("Website", "Won", "Confirmed by owner")));
        Assert.Empty(db.LeadTimelines);
    }

    [Fact]
    public async Task ObservationsAreAppendOnlyAndCaptureServerFeatures()
    {
        using var db = Database(); var owner = Guid.NewGuid(); var lead = Lead(owner);
        db.Leads.Add(lead); await db.SaveChangesAsync(); var controller = Controller(db, owner);
        Assert.IsType<OkObjectResult>(await controller.Observe(lead.Id, new("Website", "NeedConfirmed", "Owner confirmed no website", Features: [999], ScoringVersion: "injected")));
        var first = Assert.Single(db.LeadTimelines);
        var recorded = ProspectsController.Read(first)!;
        Assert.Equal("features-v1", recorded.ScoringVersion);
        Assert.Equal(4, recorded.Features!.Length);
        Assert.Equal(80, ProspectsController.Score(lead).Single(s => s.Service == "Website").Score);
        Assert.IsType<OkObjectResult>(await controller.Observe(lead.Id, new("Website", "NoNeed", "Owner has purchased a website")));
        Assert.Equal(2, db.LeadTimelines.Count());
        Assert.Equal(0, ProspectsController.Score(lead).Single(s => s.Service == "Website").Score);
    }

    [Fact]
    public async Task InvalidServiceAndUnsafeSourcesAreRejected()
    {
        using var db = Database(); var controller = Controller(db, Guid.NewGuid());
        Assert.IsType<BadRequestObjectResult>(await controller.Observe(Guid.NewGuid(), new("Unknown", "Won", "Owner confirmed")));
        Assert.IsType<BadRequestObjectResult>(await controller.Observe(Guid.NewGuid(), new("Website", "Won", "Owner confirmed", "javascript:alert(1)")));
        Assert.IsType<BadRequestObjectResult>(await controller.List(minScore: 101));
    }

    [Fact]
    public async Task FiltersRunBeforePaginationAndUseSameServiceForConfidence()
    {
        using var db = Database(); var owner = Guid.NewGuid(); var lead = Lead(owner);
        lead.Timelines.Add(new() { ActionType = ProspectsController.EventType, Details = JsonSerializer.Serialize(new SalesObservation("RestaurantPOS", "Qualified", "Owner requested POS demo")) });
        db.Leads.Add(lead); await db.SaveChangesAsync(); var controller = Controller(db, owner);
        var noMatch = Assert.IsType<OkObjectResult>(await controller.List(service: "Website", confidence: "High"));
        Assert.Contains("\"total\":0", JsonSerializer.Serialize(noMatch.Value));
        var match = Assert.IsType<OkObjectResult>(await controller.List(service: "RestaurantPOS", bestOnly: true));
        Assert.Contains("\"total\":1", JsonSerializer.Serialize(match.Value));
    }

    [Fact]
    public async Task TrainingPayloadExcludesEvidenceAndContactDetailsAndWonStopsProspecting()
    {
        using var db = Database(); var owner = Guid.NewGuid(); var lead = Lead(owner);
        lead.Business.Phone = "private-business-phone";
        db.Leads.Add(lead); await db.SaveChangesAsync(); var controller = Controller(db, owner);
        await controller.Observe(lead.Id, new("Website", "Won", "Private negotiation details"));
        Assert.Equal(0, ProspectsController.Score(lead).Single(s => s.Service == "Website").Score);
        var result = Assert.IsType<OkObjectResult>(await controller.TrainingData());
        var payload = JsonSerializer.Serialize(result.Value);
        Assert.Contains("features", payload);
        Assert.DoesNotContain("Private negotiation details", payload);
        Assert.DoesNotContain("private-business-phone", payload);
        Assert.DoesNotContain("Real cafe", payload);
        var attribute = typeof(ProspectsController).GetMethod(nameof(ProspectsController.TrainingData))!
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>().Single();
        Assert.Equal("Admin", attribute.Roles);
    }
}
