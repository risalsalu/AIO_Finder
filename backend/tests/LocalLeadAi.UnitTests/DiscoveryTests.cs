using System.Security.Claims;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;

namespace LocalLeadAi.UnitTests;

public class DiscoveryTests
{
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static ControllerContext Context(Guid user, bool admin = false) => new() { HttpContext = new DefaultHttpContext {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, admin ? "Admin" : "User")], "test")) } };
    private static SearchController Controller(AppDbContext db, Guid owner, INearbySearchService? provider = null) => new(provider ?? Mock.Of<INearbySearchService>(), new UnitOfWork(db), new ConfigurationBuilder().Build()) { ControllerContext = Context(owner) };
    private static Business Listing(string name = "Test listing", string id = "osm-node-123") => new() { Name = name, GooglePlaceId = id, Category = "clinic", Latitude = 10, Longitude = 20, Phone = "+91 99999 12345" };
    private static JsonElement Json(OkObjectResult result) => JsonSerializer.SerializeToElement(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public async Task RankedDiscoveryPreservesDistinctAdjacentBusinessesAndRecordsProvenance()
    {
        using var db = Db(); var owner = Guid.NewGuid();
        var provider = new Mock<INearbySearchService>();
        provider.Setup(p => p.SearchNearbyAsync("clinic", 10, 20, 3)).ReturnsAsync(new[] { Listing("Clinic A", "osm-node-1"), Listing("Clinic B", "osm-node-2") });
        var controller = Controller(db, owner, provider.Object);
        var json = Json(Assert.IsType<OkObjectResult>(await controller.RankedNearby(db, "clinic", 10, 20, 3, "Website")));
        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.False(json.GetProperty("fromCache").GetBoolean());
        Assert.All(json.GetProperty("items").EnumerateArray(), item => {
            Assert.Equal("OpenStreetMap", item.GetProperty("source").GetProperty("provider").GetString());
            Assert.Equal("Low", item.GetProperty("recommended").GetProperty("confidence").GetString());
        });
        Assert.Equal(2, db.Businesses.Count());
        var run = db.ApiCaches.Single(c => c.CacheKey.StartsWith("ranked-discovery:"));
        Assert.Contains(owner.ToString(), run.CacheKey);
        var again = Json(Assert.IsType<OkObjectResult>(await controller.RankedNearby(db, "clinic", 10, 20, 3, "Website")));
        Assert.True(again.GetProperty("fromCache").GetBoolean());
        provider.Verify(p => p.SearchNearbyAsync("clinic", 10, 20, 3), Times.Once);
    }

    [Fact]
    public async Task LibraryDoesNotLeakAnotherOwnersQualificationAndRejectsFixtures()
    {
        using var db = Db(); var owner = Guid.NewGuid(); var b = Listing();
        var lead = new Lead { Business = b, AssignedUserId = Guid.NewGuid() };
        lead.Timelines.Add(new() { ActionType = ProspectsController.EventType, Details = JsonSerializer.Serialize(new SalesObservation("Website", "Qualified", "Hidden account negotiation")) });
        db.Leads.Add(lead); db.Businesses.Add(Listing("Fabricated", "mock-fixture")); await db.SaveChangesAsync();
        var result = Json(Assert.IsType<OkObjectResult>(await Controller(db, owner).DiscoveryLibrary(db, service: "Website")));
        Assert.Equal(1, result.GetProperty("total").GetInt32());
        Assert.Equal(45, result.GetProperty("items")[0].GetProperty("recommended").GetProperty("score").GetInt32());
        Assert.DoesNotContain("Hidden account negotiation", result.GetRawText());
        Assert.DoesNotContain("Fabricated", result.GetRawText());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("items")[0].GetProperty("existingLeadId").ValueKind);
    }

    [Fact]
    public async Task ImportIsIdempotentKeepsEvidenceLowConfidenceAndDoesNotOverwriteBusiness()
    {
        using var db = Db(); var owner = Guid.NewGuid(); var b = Listing(); b.Email = "owner@example.test";
        db.Businesses.Add(b); await db.SaveChangesAsync(); var controller = Controller(db, owner);
        var request = new ImportDiscoveryRequest([b.Id, b.Id], "Website", 40);
        var jobs = new Mock<IBackgroundJobClient>();
        var first = Json(Assert.IsType<OkObjectResult>(await controller.ImportDiscovery(db, jobs.Object, request)));
        Assert.Single(first.GetProperty("imported").EnumerateArray());
        Assert.False(first.GetProperty("outreachSent").GetBoolean());
        Assert.Single(db.Leads); var timeline = Assert.Single(db.LeadTimelines);
        var evidence = DiscoveryRanking.Read(timeline)!;
        Assert.Equal("Low", evidence.Confidence); Assert.Equal(45, evidence.Score);
        Assert.Equal("https://www.openstreetmap.org/node/123", evidence.SourceUrl);
        Assert.Null(ProspectsController.Read(timeline)); // Import is not a positive training/qualification label.
        var second = Json(Assert.IsType<OkObjectResult>(await controller.ImportDiscovery(db, jobs.Object, request)));
        Assert.Empty(second.GetProperty("imported").EnumerateArray());
        Assert.Single(db.Leads); Assert.Single(db.LeadTimelines);
        Assert.Equal("owner@example.test", b.Email); Assert.Equal("Test listing", b.Name);
        Assert.Equal(owner, db.Leads.Single().AssignedUserId);
    }

    [Fact]
    public async Task ImportSnapshotsAreUserBoundExpireAndRejectNonMemberIds()
    {
        using var db = Db(); var owner = Guid.NewGuid(); var b = Listing(); db.Businesses.Add(b);
        var run = new ApiCache { ExpiresAt = DateTime.UtcNow.AddHours(1), ResponseJson = JsonSerializer.Serialize(new DiscoverySnapshot([])) };
        run.CacheKey = $"ranked-discovery:{owner}:{run.Id}"; db.ApiCaches.Add(run); await db.SaveChangesAsync();
        var request = new ImportDiscoveryRequest([b.Id], RunId: run.Id);
        Assert.IsType<BadRequestObjectResult>(await Controller(db, Guid.NewGuid()).ImportDiscovery(db, Mock.Of<IBackgroundJobClient>(), request));
        Assert.IsType<BadRequestObjectResult>(await Controller(db, owner).ImportDiscovery(db, Mock.Of<IBackgroundJobClient>(), request));
        run.ResponseJson = JsonSerializer.Serialize(new DiscoverySnapshot([DiscoveryRanking.Rank(b, null, "Website")!]));
        run.ExpiresAt = DateTime.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await Controller(db, owner).ImportDiscovery(db, Mock.Of<IBackgroundJobClient>(), request));
        Assert.Empty(db.Leads);
    }

    [Fact]
    public async Task UnsupportedProviderAndBelowThresholdAreSkippedWithoutChangingStoredData()
    {
        using var db = Db(); var owner = Guid.NewGuid(); var fixture = Listing(id: "mock-123"); var real = Listing(id: "osm-way-123");
        db.Businesses.AddRange(fixture, real); await db.SaveChangesAsync();
        var result = Json(Assert.IsType<OkObjectResult>(await Controller(db, owner).ImportDiscovery(db, Mock.Of<IBackgroundJobClient>(), new([fixture.Id, real.Id], "Website", 80))));
        Assert.Equal(2, result.GetProperty("skipped").GetArrayLength()); Assert.Empty(db.Leads); Assert.Equal(2, db.Businesses.Count());
    }

    [Fact]
    public async Task RefreshFailureReturns503RatherThanPresentingOldCacheAsFresh()
    {
        using var db = Db(); var owner = Guid.NewGuid();
        var provider = new Mock<INearbySearchService>(); provider.Setup(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>())).ThrowsAsync(new HttpRequestException("Unavailable"));
        db.ApiCaches.Add(new() { CacheKey = "nearby_search:clinic:10:20:3", ResponseJson = "[]", ExpiresAt = DateTime.UtcNow.AddDays(1) }); await db.SaveChangesAsync();
        var response = Assert.IsType<ObjectResult>(await Controller(db, owner, provider.Object).RankedNearby(db, "clinic", 10, 20, 3, refresh: true));
        Assert.Equal(503, response.StatusCode); Assert.Single(db.ApiCaches); Assert.Empty(db.Leads);
    }

    [Fact]
    public async Task WorkspaceViewsRespectOwnershipAndReportActualCounts()
    {
        using var db = Db(); var owner = Guid.NewGuid();
        var own = new Lead { AssignedUserId = owner, Business = Listing(), ReminderDate = DateTime.UtcNow.AddDays(-1), Status = LeadStatus.FollowUp };
        own.Timelines.Add(new() { ActionType = "NoteAdded", Details = "Own activity" });
        var hidden = new Lead { AssignedUserId = Guid.NewGuid(), Business = Listing("Private business", "osm-node-456"), Status = LeadStatus.Won };
        hidden.Timelines.Add(new() { ActionType = "NoteAdded", Details = "Private activity" });
        db.Leads.AddRange(own, hidden); await db.SaveChangesAsync();
        var controller = new WorkspaceController(db) { ControllerContext = Context(owner) };
        Assert.Equal(1, Json(Assert.IsType<OkObjectResult>(await controller.Accounts(dueOnly: true))).GetProperty("total").GetInt32());
        Assert.Equal(0, Json(Assert.IsType<OkObjectResult>(await controller.Accounts("clients"))).GetProperty("total").GetInt32());
        var activity = Json(Assert.IsType<OkObjectResult>(await controller.Activity()));
        Assert.DoesNotContain("Private", activity.GetRawText());
        var reports = Json(Assert.IsType<OkObjectResult>(await controller.Reports()));
        Assert.Equal(1, reports.GetProperty("totalLeads").GetInt32()); Assert.Equal(0, reports.GetProperty("won").GetInt32());
        Assert.DoesNotContain("revenue", reports.GetRawText());
    }

    [Fact]
    public void CategoryMatchingCannotInventNeedOrContactability()
    {
        var b = Listing(); b.Phone = "Not available from provider"; b.Email = null;
        Assert.False(DiscoveryRanking.HasContact(b));
        foreach (var category in new[] { "clinic", "logistics", "gym", "restaurant" })
        {
            b.Category = category;
            Assert.All(ProspectsController.Score(new Lead { Business = b }), score => { Assert.True(score.Score < 60); Assert.Equal("Low", score.Confidence); });
        }
        Assert.Null(DiscoveryRanking.Source(Listing(id: "osm-node-0")));
        foreach (var category in new[] { "hairdresser", "beauty", "doctors", "training" })
        {
            b.Category = category;
            Assert.Equal(30, ProspectsController.Score(new Lead { Business = b }).Single(s => s.Service == "WhatsAppAutomation").Score);
        }
    }

    [Theory]
    [InlineData("salon", "hairdresser|beauty")]
    [InlineData("wholesale", "wholesale|trade")]
    [InlineData("coaching", "tutoring")]
    [InlineData("logistics", "logistics")]
    public void DiscoveryCategoriesUseRelevantProviderTags(string category, string expected)
    {
        using var http = new HttpClient(); var provider = new OverpassSearchService(http);
        var method = typeof(OverpassSearchService).GetMethod("BuildOverpassQuery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("fr-FR");
            var query = (string)method.Invoke(provider, [category, 10.5, 20.25, 3000.0])!;
            Assert.Contains(expected, query); Assert.Contains("(around:3000,10.5,20.25)", query);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void UntrustedCustomCategoryCannotBreakOutOfQuotedProviderRegex()
    {
        using var http = new HttpClient(); var provider = new OverpassSearchService(http);
        var method = typeof(OverpassSearchService).GetMethod("BuildOverpassQuery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var query = (string)method.Invoke(provider, ["custom\";out;", 10.0, 20.0, 3000.0])!;
        Assert.Contains("\\u0022", query);
        Assert.DoesNotContain("~\"custom\";out;", query);
    }
}
