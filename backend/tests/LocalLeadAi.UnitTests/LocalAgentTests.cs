using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LocalLeadAi.UnitTests;

public class LocalAgentTests
{
    private const string Key = "test-agent-service-key-12345678901234567890";
    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?> { ["ScoringWeights:NoWebsite"] = "40" }).Build();
    private static IOptions<LocalAgentOptions> Enabled() => Options.Create(new LocalAgentOptions { Enabled = true, ApiKey = Key });

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> callback) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => callback(request);
    }

    private static AgentAuditResult Result(Guid id) => new(id, new WebsiteAnalysis
    { WebsiteQualityScore = 0, PageSpeedScore = null, AnalyzedAt = DateTime.UtcNow },
        new AgentScore(95, new() { ["No Website"] = 40 }, DateTime.UtcNow), "deterministic");

    [Theory]
    [InlineData("http://example.com/")]
    [InlineData("http://127.0.0.1/agent/")]
    [InlineData("http://user:pass@127.0.0.1/")]
    [InlineData("http://127.0.0.1/?secret=x")]
    public void EnabledClientRejectsNonlocalOrAmbiguousEndpoints(string url) =>
        Assert.False(new LocalAgentOptions { Enabled = true, BaseUrl = url, ApiKey = Key }.IsValid());

    [Fact]
    public async Task ClientAuthenticatesAndPreservesConfiguredScoringWeights()
    {
        var id = Guid.NewGuid();
        using var http = new HttpClient(new Handler(async request =>
        {
            Assert.Equal("http://127.0.0.1:8001/v1/audits/website", request.RequestUri!.AbsoluteUri);
            Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
            Assert.Equal(Key, request.Headers.Authorization.Parameter);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.Equal(id, body.RootElement.GetProperty("businessId").GetGuid());
            Assert.Equal(40, body.RootElement.GetProperty("weights").GetProperty("noWebsite").GetDouble());
            Assert.DoesNotContain("password", await request.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(Result(id)) };
        }));
        var result = await new LocalAgentClient(http, Enabled(), Config()).AuditAsync(new Business { Id = id, Name = "Example" });
        Assert.Equal(95, result.LeadScore.FinalScore);
        Assert.Null(result.Analysis.PageSpeedScore);
    }

    [Fact]
    public async Task ClientRejectsMismatchedAndInvalidAuditResponses()
    {
        using var wrong = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = JsonContent.Create(Result(Guid.NewGuid())) })));
        await Assert.ThrowsAsync<JsonException>(() => new LocalAgentClient(wrong, Enabled(), Config()).AuditAsync(new() { Name = "Example" }));
        using var unauthorized = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized))));
        await Assert.ThrowsAsync<HttpRequestException>(() => new LocalAgentClient(unauthorized, Enabled(), Config()).AuditAsync(new() { Name = "Example" }));
    }

    [Fact]
    public async Task AgentAuditIsPersistedAndOfflineFailuresPreserveTheLastResult()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var business = new Business { Name = "Agent Business", GooglePlaceId = "agent-fixture" };
        db.Businesses.Add(business); await db.SaveChangesAsync();
        var online = true;
        using var http = new HttpClient(new Handler(_ => online
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Result(business.Id)) })
            : throw new HttpRequestException("Agent is offline")));
        using var builtInHttp = new HttpClient(new Handler(_ => throw new Exception("Enabled agent must not silently fall back")));
        var builtIn = new WebsiteAnalysisService(new UnitOfWork(db), builtInHttp, Config(), NullLogger<WebsiteAnalysisService>.Instance);
        var service = new AgentWebsiteAnalysisService(new UnitOfWork(db), new LocalAgentClient(http, Enabled(), Config()), builtIn,
            Enabled(), NullLogger<AgentWebsiteAnalysisService>.Instance);
        await service.AnalyzeWebsiteAsync(business.Id);
        Assert.Equal(95, business.LeadScore!.FinalScore);
        Assert.Contains("No Website", business.LeadScore.ScoringDetails);
        Assert.Single(db.WebsiteAnalyses);
        online = false;
        await Assert.ThrowsAsync<HttpRequestException>(() => service.AnalyzeWebsiteAsync(business.Id));
        Assert.Equal(95, business.LeadScore.FinalScore);
    }

    [Fact]
    public async Task DisabledClientDoesNotContactAgent()
    {
        using var http = new HttpClient(new Handler(_ => throw new Exception("Unexpected agent call")));
        var client = new LocalAgentClient(http, Options.Create(new LocalAgentOptions()), Config());
        Assert.Equal(new AgentStatus(false, false), await client.GetStatusAsync());
    }

    [Fact]
    public async Task UnchangedDemoAuditsDoNotCallTheAgentOrOverwriteExampleResults()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var business = new Business
        {
            Id = Guid.Parse("a5180f9e-c852-47cc-9e67-d3eb97c11f71"), GooglePlaceId = "chicago-coffee-roasters-1",
            Name = "Demo", Website = "https://chicagocoffeeroasters-fake.com",
        };
        business.WebsiteAnalysis = new WebsiteAnalysis { BusinessId = business.Id, WebsiteQualityScore = 82.5 };
        db.Businesses.Add(business); await db.SaveChangesAsync();
        using var http = new HttpClient(new Handler(_ => throw new Exception("Demo fixture must never call agent")));
        var builtIn = new WebsiteAnalysisService(new UnitOfWork(db), http, Config(), NullLogger<WebsiteAnalysisService>.Instance);
        var service = new AgentWebsiteAnalysisService(new UnitOfWork(db), new LocalAgentClient(http, Enabled(), Config()), builtIn,
            Enabled(), NullLogger<AgentWebsiteAnalysisService>.Instance);
        await service.AnalyzeWebsiteAsync(business.Id);
        await builtIn.AnalyzeWebsiteAsync(business.Id);
        Assert.Equal(82.5, business.WebsiteAnalysis.WebsiteQualityScore);
        business.Website = "https://example.com";
        Assert.False(DemoBusinesses.IsUnchangedFixture(business));
        var real = new Business { Name = "Real", Website = "https://chicagocoffeeroasters-fake.com" };
        Assert.False(DemoBusinesses.IsUnchangedFixture(real));
    }
}
