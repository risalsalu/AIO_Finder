using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.DTOs.Discovery;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;

namespace LocalLeadAi.UnitTests;

public class DailyQualificationTests
{
    [Fact]
    public async Task NewSearchPreservesEarlierReviewCandidates()
    {
        using var db = Db();
        var service = new DailyQualificationService(db, new Mock<IDailyEvidenceSource>().Object);
        var previous = new ScheduledPotentialLeadRecord(Guid.NewGuid(), "Kerala", "Kochi", "Kerala", "builder", "Website", 45, "Medium", true, DateTime.UtcNow);
        var healthcare = previous with { BusinessId = Guid.NewGuid(), MatchedCategory = "clinic" };
        await service.SaveCandidatesAsync([previous]);
        await service.SaveCandidatesAsync([healthcare]);
        var saved = await DailyQualificationService.CandidatesAsync(db);
        Assert.Contains(saved, r => r.BusinessId == previous.BusinessId);
        Assert.Contains(saved, r => r.BusinessId == healthcare.BusinessId);
        Assert.Equal(2, saved.Length);
    }
    private static AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static Business Business() => new() { Name = "Example Dental", Category = "dentist", City = "Kochi", Phone = "+919847011111",
        GooglePlaceId = "osm-node-9001", Latitude = 9.93, Longitude = 76.26 };
    private static Mock<IDailyEvidenceSource> Source(Business b, string provider = "Operational", string discovery = "NoOfficialWebsite",
        bool completed = true, int failures = 0, bool hasSite = false, bool healthy = false)
    {
        var source = new Mock<IDailyEvidenceSource>(MockBehavior.Strict);
        source.Setup(s => s.VerifyBusinessAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DailyBusinessEvidence(provider, "Provider result.", b.Phone, SourceUrl: "https://maps.google.com/example"));
        source.Setup(s => s.DiscoverWebsiteAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentContactResult(b.Id, hasSite ? "WebsiteMatched" : "Unconfirmed", hasSite ? [b.Phone!] : [],
                hasSite, false, hasSite ? [new("https://exampledental.example/contact", "Business name, city and phone found.")] : [],
                DateTime.UtcNow, "official-website-evidence", Website: hasSite ? "https://exampledental.example" : null,
                DiscoveryStatus: discovery, SearchCompleted: completed, FetchFailures: failures));
        source.Setup(s => s.AuditAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentAuditResult(b.Id, new WebsiteAnalysis { AnalyzedAt = DateTime.UtcNow,
                HasHttps = healthy, SeoTitle = healthy ? "Example Dental" : null, SeoDescription = healthy ? "Appointments" : null },
                new AgentScore(20, [], DateTime.UtcNow), "deterministic"));
        return source;
    }

    [Fact]
    public async Task NoWebsiteRequiresIndependentBusinessPhoneAndCompletedSearch()
    {
        using var db = Db(); var b = Business(); db.Businesses.Add(b); await db.SaveChangesAsync();
        var source = Source(b);
        var proof = await new DailyQualificationService(db, source.Object).QualifyAsync(b);
        Assert.Equal("Shortlisted", proof.Status);
        Assert.True(proof.BusinessVerified && proof.ContactVerified);
        Assert.Equal("Unconfirmed", proof.BuyingInterest);
        Assert.Equal("Website", proof.Service);
        Assert.Equal(6, proof.Checks.Length);
        Assert.All(proof.Checks, c => Assert.Equal("Passed", c.State));
        Assert.NotNull(DailyQualificationService.Rank(b, proof));
        source.Verify(s => s.AuditAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Unavailable", "NoOfficialWebsite", true, 0)]
    [InlineData("Operational", "ProviderUnavailable", false, 0)]
    [InlineData("Operational", "NoOfficialWebsite", false, 0)]
    [InlineData("Operational", "NoOfficialWebsite", true, 1)]
    [InlineData("Operational", "Ambiguous", true, 0)]
    [InlineData("NotOperational", "NoOfficialWebsite", true, 0)]
    public async Task UncertainEvidenceStaysInReview(string provider, string discovery, bool complete, int failures)
    {
        using var db = Db(); var b = Business();
        var source = Source(b, provider, discovery, complete, failures);
        var proof = await new DailyQualificationService(db, source.Object).QualifyAsync(b);
        Assert.Equal("Review", proof.Status);
        Assert.Null(DailyQualificationService.Rank(b, proof));
        Assert.Null(proof.Service);
    }

    [Fact]
    public async Task KnownWebsiteCannotBecomeMissingWhenSearchFindsNothing()
    {
        using var db = Db(); var b = Business(); b.Website = "https://exampledental.example";
        var proof = await new DailyQualificationService(db, Source(b).Object).QualifyAsync(b);
        Assert.Equal("Review", proof.Status);
        Assert.Equal("Unconfirmed", proof.WebsiteState);
        Assert.Equal(b.Website, proof.Website);
    }

    [Theory]
    [InlineData(false, "Shortlisted")]
    [InlineData(true, "Excluded")]
    public async Task FoundWebsiteIsAssessedBeforeShortlistingWithoutChangingSavedFacts(bool healthy, string expected)
    {
        using var db = Db(); var b = Business();
        var source = Source(b, "Unavailable", "WebsiteFound", hasSite: true, healthy: healthy);
        var proof = await new DailyQualificationService(db, source.Object).QualifyAsync(b);
        Assert.Equal(expected, proof.Status);
        Assert.Equal("OfficialWebsiteFound", proof.WebsiteState);
        Assert.Null(b.Website);
        source.Verify(s => s.AuditAsync(It.Is<Business>(c => c.Website == proof.Website), It.IsAny<CancellationToken>()), Times.Once);
        if (!healthy)
        {
            Assert.Equal("WebsiteRedesign", proof.Service);
            Assert.Equal(proof.Website, DailyQualificationService.Rank(b, proof)!.Business.Website);
        }
    }

    [Fact]
    public async Task ConflictingProviderPhoneIsNeverReplacedOrShortlisted()
    {
        using var db = Db(); var b = Business(); var original = b.Phone;
        var source = Source(b);
        source.Setup(s => s.VerifyBusinessAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DailyBusinessEvidence("Operational", "Unique name and location.", "+919847022222"));
        var proof = await new DailyQualificationService(db, source.Object).QualifyAsync(b);
        Assert.Equal("Review", proof.Status);
        Assert.Contains(proof.Checks, c => c.Step == "Check contact" && c.State == "Conflict");
        Assert.Equal(original, b.Phone);
        source.Verify(s => s.DiscoverWebsiteAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CachedEvidenceExpiresAndChangesToContactInvalidateItImmediately()
    {
        using var db = Db(); var b = Business(); var source = Source(b);
        var service = new DailyQualificationService(db, source.Object);
        var proof = await service.QualifyAsync(b);
        await service.QualifyAsync(b);
        source.Verify(s => s.VerifyBusinessAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Null(DailyQualificationService.Rank(b, proof with { CheckedAt = DateTime.UtcNow.AddDays(-2) }));
        b.Phone = "+919847022222";
        Assert.Null(DailyQualificationService.Rank(b, proof));
        Assert.Empty(await DailyQualificationService.ReadAsync(db, [b]));
    }

    [Fact]
    public async Task ProviderTimeoutCannotCreateWebsiteDefectOrAbsence()
    {
        using var db = Db(); var b = Business(); var source = Source(b);
        source.Setup(s => s.DiscoverWebsiteAsync(It.IsAny<Business>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Sensitive provider detail"));
        var proof = await new DailyQualificationService(db, source.Object).QualifyAsync(b);
        Assert.Equal("Review", proof.Status);
        Assert.DoesNotContain("Sensitive", JsonSerializer.Serialize(proof));
        Assert.Null(proof.Service);
    }

    [Fact]
    public async Task LegacyDailyRecordsCannotBeListedOrImportedBeforeVerification()
    {
        using var db = Db(); var b = Business(); db.Businesses.Add(b); await db.SaveChangesAsync();
        var record = new ScheduledPotentialLeadRecord(b.Id, "Kerala", "Kochi", "Kerala", "dentist", "Website", 45, "Low", true, DateTime.UtcNow);
        var scheduled = new Mock<IScheduledDiscoveryService>();
        scheduled.Setup(s => s.GetConfigAsync()).ReturnsAsync(new ScheduledDiscoveryConfig());
        scheduled.Setup(s => s.GetRecentRunsAsync(10)).ReturnsAsync(Array.Empty<ScheduledDiscoveryRunSummary>());
        scheduled.Setup(s => s.GetAllCapturedRecordsAsync()).ReturnsAsync(new[] { record });
        var controller = new ScheduledLeadsController(db, scheduled.Object, Mock.Of<IBackgroundJobClient>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Admin")], "test")) } }
        };
        var listed = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.List()).Value);
        Assert.Equal(0, listed.GetProperty("total").GetInt32());
        var review = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.ReviewQueue()).Value);
        Assert.Equal(1, review.GetProperty("total").GetInt32());
        var imported = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(await controller.ImportToCrm(new ImportScheduledLeadsRequest([b.Id]))).Value);
        Assert.Empty(imported.GetProperty("imported").EnumerateArray());
        Assert.Empty(db.Leads);
    }

    private sealed class ProviderHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://places.googleapis.com/v1/places:searchText", request.RequestUri!.AbsoluteUri);
            Assert.Contains("places.websiteUri", request.Headers.GetValues("X-Goog-FieldMask").Single());
            Assert.Equal("test-verification-key", request.Headers.GetValues("X-Goog-Api-Key").Single());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    [Theory]
    [InlineData("OPERATIONAL", false, "Operational")]
    [InlineData("CLOSED_PERMANENTLY", false, "Closed")]
    [InlineData("CLOSED_TEMPORARILY", false, "NotOperational")]
    [InlineData("OPERATIONAL", true, "Ambiguous")]
    public async Task IndependentProviderNeedsUniqueMatchingNameAndLocation(string status, bool duplicate, string expected)
    {
        var b = Business();
        var place = new { displayName = new { text = b.Name }, location = new { latitude = b.Latitude, longitude = b.Longitude },
            businessStatus = status, internationalPhoneNumber = b.Phone, websiteUri = "https://exampledental.example" };
        var response = JsonSerializer.Serialize(new { places = duplicate ? new[] { place, place } : [place] });
        using var http = new HttpClient(new ProviderHandler(response));
        var clients = new Mock<IHttpClientFactory>(); clients.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(http);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Google:ApiKey"] = "test-provider-key", ["Google:VerificationApiKey"] = "test-verification-key" }).Build();
        var agent = new LocalAgentClient(new HttpClient(), Microsoft.Extensions.Options.Options.Create(new LocalAgentOptions()), config);
        var result = await new DailyEvidenceSource(agent, clients.Object, config).VerifyBusinessAsync(b, default);
        Assert.Equal(expected, result.State);
        if (!duplicate) Assert.Equal(place.websiteUri, result.Website);
    }
}
