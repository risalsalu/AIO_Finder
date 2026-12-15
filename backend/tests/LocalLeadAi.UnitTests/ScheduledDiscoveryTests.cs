using System.Security.Claims;
using System.Text.Json;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.DTOs.Discovery;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LocalLeadAi.UnitTests;

public class ScheduledDiscoveryTests
{
    [Fact]
    public async Task DailyBatchCapsAtFiftyAndReplacesPreviousShortlist()
    {
        using var db = Db();
        var provider = new Mock<INearbySearchService>();
        var round = 0;
        provider.Setup(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>()))
            .ReturnsAsync((string category, double lat, double lng, double radius) =>
                Math.Abs(lat - 9.9312) < .01 && category == "clinic"
                    ? Enumerable.Range(1, 55).Select(i => new Business { Name = $"Candidate {round}-{i}", GooglePlaceId = $"osm-node-{10000 + round * 100 + i}", Category = "clinic", Phone = "+919847011111" }).ToArray()
                    : Array.Empty<Business>());
        var service = new ScheduledDiscoveryService(db, provider.Object, Mock.Of<IRecurringJobManager>(), NullLogger<ScheduledDiscoveryService>.Instance, Qualification(db));
        await service.RunScheduledDiscoveryAsync(manualTrigger: true);
        var first = await service.GetAllCapturedRecordsAsync();
        Assert.Equal(50, first.Count);
        round++;
        await service.RunScheduledDiscoveryAsync(manualTrigger: true);
        var next = await service.GetAllCapturedRecordsAsync();
        Assert.Equal(50, next.Count);
        Assert.Empty(first.Select(l => l.BusinessId).Intersect(next.Select(l => l.BusinessId)));
    }

    [Fact]
    public void DailyQualificationRequiresContactDetailsAndWebsiteEvidence()
    {
        var b = new Business { Name = "Test", GooglePlaceId = "osm-node-1234", Category = "clinic", City = "Kochi" };
        Assert.False(DiscoveryRanking.IsDailyWebsiteCandidate(b));
        b.Phone = "+919847011111";
        Assert.True(DiscoveryRanking.IsDailyWebsiteCandidate(b));
        b.Website = "https://example.com";
        Assert.False(DiscoveryRanking.IsDailyWebsiteCandidate(b));
        b.WebsiteAnalysis = new WebsiteAnalysis { HasHttps = false, AnalyzedAt = DateTime.UtcNow.AddDays(-31) };
        Assert.False(DiscoveryRanking.IsDailyWebsiteCandidate(b));
        b.WebsiteAnalysis.AnalyzedAt = DateTime.UtcNow;
        Assert.True(DiscoveryRanking.IsDailyWebsiteCandidate(b));
    }
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static DailyQualificationService Qualification(AppDbContext db)
    {
        var source = new Mock<IDailyEvidenceSource>();
        source.Setup(s => s.VerifyBusinessAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Business b, CancellationToken _) => new DailyBusinessEvidence("Operational", "Matched independent provider.", b.Phone));
        source.Setup(s => s.DiscoverWebsiteAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Business b, CancellationToken _) => new LocalLeadAi.Infrastructure.Services.AgentContactResult(b.Id,
                "Unconfirmed", [], false, false, [], DateTime.UtcNow, "official-website-evidence",
                DiscoveryStatus: "NoOfficialWebsite", SearchCompleted: true));
        return new(db, source.Object);
    }

    private static ControllerContext Context(Guid userId, bool admin = false) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, admin ? "Admin" : "User")],
                "test"))
        }
    };

    private static JsonElement Json(IActionResult result)
    {
        var ok = Assert.IsType<OkObjectResult>(result);
        return JsonSerializer.SerializeToElement(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    [Fact]
    public async Task DefaultConfigIsDaily9OClockIstAndUpdatesSyncHangfire()
    {
        using var db = Db();
        var recurring = new Mock<IRecurringJobManager>();
        var service = new ScheduledDiscoveryService(db, Mock.Of<INearbySearchService>(), recurring.Object, NullLogger<ScheduledDiscoveryService>.Instance, Qualification(db));

        var defaults = await service.GetConfigAsync();
        Assert.True(defaults.Enabled);
        Assert.Equal("Kerala", defaults.Region);
        Assert.Equal(9, defaults.Hour);
        Assert.True(defaults.ContactableOnly);
        Assert.Equal(0, defaults.Minute);
        Assert.Equal(30, defaults.MinScore);
        Assert.Contains("architect", defaults.Categories);
        Assert.Contains("home services", defaults.Categories);
        Assert.Contains("manufacturer", defaults.Categories);
        Assert.DoesNotContain("restaurant", defaults.Categories);
        Assert.DoesNotContain("salon", defaults.Categories);

        var updated = await service.UpdateConfigAsync(new UpdateScheduledDiscoveryConfigRequest(true, "India", 12, 0, "Any", 40, false, ["restaurant", "clinic"]));
        Assert.Equal("India", updated.Region);
        Assert.Equal(40, updated.MinScore);
        recurring.Verify(r => r.AddOrUpdate(
            ScheduledDiscoveryService.RecurringJobId,
            It.IsAny<Job>(),
            "0 9 * * *",
            It.IsAny<RecurringJobOptions>()), Times.Once);

        await service.UpdateConfigAsync(new UpdateScheduledDiscoveryConfigRequest(false, "Kerala", 12, 0));
        recurring.Verify(r => r.RemoveIfExists(ScheduledDiscoveryService.RecurringJobId), Times.Once);
    }

    [Fact]
    public async Task ScheduledRunCapturesOnlyPotentialLeadsAndExcludesLowFitOrFixtures()
    {
        using var db = Db();
        var recurring = new Mock<IRecurringJobManager>();
        var provider = new Mock<INearbySearchService>();

        // Only return businesses for Kochi to keep the test focused; other hubs return empty.
        provider.Setup(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>()))
            .ReturnsAsync((string cat, double lat, double lng, double _) =>
            {
                if (Math.Abs(lat - 9.9312) < 0.01 && cat == "clinic")
                {
                    return
                    [
                        new Business { Name = "Kochi Dental Clinic", GooglePlaceId = "osm-node-1001", Category = "clinic", Latitude = 9.9312, Longitude = 76.2673, Phone = "+91 98470 11111" }, // Score 45 (Website missing) & 40 (RestaurantPOS) -> Potential!
                        new Business { Name = "Low Fit Hardware", GooglePlaceId = "osm-node-1002", Category = "hardware", Website = "https://example.com", Latitude = 9.9315, Longitude = 76.2675 }, // Score 15 -> Filtered out!
                        new Business { Name = "Fake Fixture", GooglePlaceId = "mock-999", Category = "clinic", Latitude = 9.9316, Longitude = 76.2676 } // Unverified provenance -> Filtered out!
                    ];
                }
                return Array.Empty<Business>();
            });

        var service = new ScheduledDiscoveryService(db, provider.Object, recurring.Object, NullLogger<ScheduledDiscoveryService>.Instance, Qualification(db));
        await service.UpdateConfigAsync(new UpdateScheduledDiscoveryConfigRequest(true, "Kerala", 12, 0, "Any", 30, false, ["clinic"]));

        var summary = await service.RunScheduledDiscoveryAsync("Kerala", manualTrigger: true);

        Assert.Equal("Kerala", summary.Region);
        Assert.Equal(ScheduledDiscoveryService.KeralaHubs.Length, summary.HubsTotal);
        Assert.Equal(1, summary.PotentialLeadsCaptured);

        var captured = await service.GetAllCapturedRecordsAsync();
        var onlyLead = Assert.Single(captured);
        Assert.Equal("Kochi", onlyLead.HubName);
        Assert.Equal("Kerala", onlyLead.State);
        Assert.True(onlyLead.RecommendedScore >= 40);

        // Verify controller List & ImportToCrm work end-to-end
        var userId = Guid.NewGuid();
        var controller = new ScheduledLeadsController(db, service, Mock.Of<IBackgroundJobClient>())
        {
            ControllerContext = Context(userId)
        };

        var listJson = Json(await controller.List(region: "Kerala", minScore: 30));
        Assert.Equal(1, listJson.GetProperty("total").GetInt32());
        Assert.Equal("Kochi Dental Clinic", listJson.GetProperty("items")[0].GetProperty("business").GetProperty("name").GetString());

        var importJson = Json(await controller.ImportToCrm(new ImportScheduledLeadsRequest([onlyLead.BusinessId], "Any", 30)));
        Assert.Single(importJson.GetProperty("imported").EnumerateArray());
        Assert.Single(db.Leads);

        // Second import is idempotent
        var secondImport = Json(await controller.ImportToCrm(new ImportScheduledLeadsRequest([onlyLead.BusinessId], "Any", 30)));
        Assert.Empty(secondImport.GetProperty("imported").EnumerateArray());
        Assert.Single(secondImport.GetProperty("skipped").EnumerateArray());
    }
}
