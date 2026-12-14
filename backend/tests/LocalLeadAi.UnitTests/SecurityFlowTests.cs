using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.DTOs.Auth;
using LocalLeadAi.Application.DTOs.Lead;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Application.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using LocalLeadAi.Infrastructure.Security;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Moq;

namespace LocalLeadAi.UnitTests;

public class SecurityFlowTests
{
    private static AppDbContext CreateDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class Mailbox : IPasswordResetDelivery
    {
        public bool IsAvailable { get; set; } = true;
        public string Token { get; private set; } = "";
        public Task SendAsync(string email, string token) { Token = token; return Task.CompletedTask; }
    }

    private static AuthService Auth(AppDbContext db, Mailbox mail) => new(new UnitOfWork(db),
        new PasswordHasher(), Mock.Of<IJwtProvider>(), NullLogger<AuthService>.Instance, mail);

    [Fact]
    public async Task PasswordRecoveryRejectsStaticExpiredWrongAccountAndReusedTokens()
    {
        using var db = CreateDb();
        var user = new User { Email = "owner@example.test", FirstName = "Owner", LastName = "Test", PasswordHash = "old" };
        var other = new User { Email = "other@example.test", FirstName = "Other", LastName = "Test", PasswordHash = "other" };
        user.RefreshTokens.Add(new RefreshToken { UserId = user.Id, Token = "session", ExpiresAt = DateTime.UtcNow.AddDays(1) });
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();
        var mail = new Mailbox();
        var service = Auth(db, mail);
        ResetPasswordRequest Request(string token, string? email = null) => new()
        { Email = email ?? user.Email, Token = token, NewPassword = "NewSecurePassword123!" };

        await Assert.ThrowsAsync<ArgumentException>(() => service.ResetPasswordAsync(Request("RESET-TOKEN-123-ABC")));
        await service.ForgotPasswordAsync(new() { Email = user.Email });
        var firstToken = mail.Token;
        Assert.Equal(64, firstToken.Length);
        Assert.DoesNotContain(user.RefreshTokens, t => t.Token == firstToken);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ResetPasswordAsync(Request(firstToken, other.Email)));
        var recovery = user.RefreshTokens.Single(t => t.Token.StartsWith("reset:"));
        recovery.ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.ResetPasswordAsync(Request(firstToken)));

        await service.ForgotPasswordAsync(new() { Email = user.Email });
        Assert.NotEqual(firstToken, mail.Token);
        await service.ResetPasswordAsync(Request(mail.Token));
        Assert.True(new PasswordHasher().VerifyPassword("NewSecurePassword123!", user.PasswordHash));
        Assert.All(user.RefreshTokens, t => Assert.True(t.IsRevoked));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ResetPasswordAsync(Request(mail.Token)));
    }

    [Fact]
    public async Task UnavailableRecoveryDeliveryDoesNotIssueTokens()
    {
        using var db = CreateDb();
        Assert.True(await Auth(db, new Mailbox { IsAvailable = false }).ForgotPasswordAsync(new() { Email = "any@example.test" }));
        Assert.Empty(db.RefreshTokens);
    }

    [Fact]
    public void EntityGraphsDoNotSerializeCredentialsOrUserCollections()
    {
        var user = new User { Email = "owner@example.test", PasswordHash = "secret-password-hash" };
        user.RefreshTokens.Add(new() { Token = "secret-refresh-token", User = user });
        var lead = new Lead { AssignedUser = user, Business = new Business { Name = "Example" } };
        user.AssignedLeads.Add(lead);
        var json = JsonSerializer.Serialize(lead, new JsonSerializerOptions { ReferenceHandler = ReferenceHandler.IgnoreCycles });
        Assert.DoesNotContain("secret-password-hash", json);
        Assert.DoesNotContain("secret-refresh-token", json);
        Assert.DoesNotContain("PasswordHash", json);
        Assert.DoesNotContain("RefreshTokens", json);
        Assert.DoesNotContain("AssignedLeads", json);
    }

    private static LeadController Controller(AppDbContext db, Guid userId, bool admin = false)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, admin ? "Admin" : "User") };
        return new(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } }
        };
    }

    [Fact]
    public async Task DiscoveryImportCrmAndExportRespectUserBoundaries()
    {
        using var db = CreateDb();
        var owner = Guid.NewGuid(); var stranger = Guid.NewGuid();
        var business = new Business { Name = "Test Business", Category = "cafe", GooglePlaceId = "test-place" };
        db.Businesses.Add(business); await db.SaveChangesAsync();
        var controller = Controller(db, owner);
        var created = Assert.IsType<CreatedAtActionResult>(await controller.CreateLead(new CreateLeadRequest { BusinessId = business.Id }));
        var lead = Assert.IsType<Lead>(created.Value);
        Assert.Equal(owner, lead.AssignedUserId);
        Assert.Single(lead.Timelines);
        Assert.IsType<OkObjectResult>(await controller.UpdateNotes(lead.Id, new() { Notes = "Follow up" }));
        Assert.IsType<OkObjectResult>(await controller.UpdateStatus(lead.Id, new() { Status = LeadStatus.Contacted }));

        var other = Controller(db, stranger);
        Assert.IsType<NotFoundObjectResult>(await other.GetLeadById(lead.Id));
        Assert.IsType<NotFoundObjectResult>(await other.UpdateNotes(lead.Id, new() { Notes = "Unauthorized" }));
        Assert.IsType<NotFoundObjectResult>(await other.UpdateStatus(lead.Id, new() { Status = LeadStatus.Won }));
        Assert.IsType<NotFoundObjectResult>(await other.UpdateTags(lead.Id, new() { Tags = "Unauthorized" }));
        Assert.IsType<NotFoundObjectResult>(await other.SetReminder(lead.Id, new() { ReminderDate = DateTime.UtcNow }));
        Assert.IsType<NotFoundObjectResult>(await other.TriggerAnalysis(lead.Id));
        var list = Assert.IsType<OkObjectResult>(await other.GetLeads(null, owner, null));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<Lead>>(list.Value));
        var export = Assert.IsType<FileContentResult>(await other.ExportLeads("json"));
        Assert.Equal("[]", System.Text.Encoding.UTF8.GetString(export.FileContents));
        Assert.Equal("Follow up", lead.Notes);
        Assert.Equal(LeadStatus.Contacted, lead.Status);
        Assert.IsType<OkObjectResult>(await Controller(db, stranger, true).GetLeadById(lead.Id));
    }

    [Theory]
    [InlineData("2026-12-11T12:00:00+05:30", "2026-12-11T06:30:00Z")]
    [InlineData("2026-12-11T06:30:00Z", "2026-12-11T06:30:00Z")]
    [InlineData("2026-12-11T06:30:00", "2026-12-11T06:30:00Z")]
    public async Task ReminderDatesAreStoredAsUtcForBothDatabaseProviders(string input, string expected)
    {
        using var db = CreateDb();
        var owner = Guid.NewGuid();
        var lead = new Lead { AssignedUserId = owner, Business = new Business { Name = "Reminder fixture" } };
        db.Leads.Add(lead);
        await db.SaveChangesAsync();
        var request = JsonSerializer.Deserialize<SetReminderRequest>(
            "{\"reminderDate\":\"" + input + "\"}", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.IsType<OkObjectResult>(await Controller(db, owner).SetReminder(lead.Id, request));
        Assert.Equal(DateTimeKind.Utc, lead.ReminderDate!.Value.Kind);
        Assert.Equal(DateTimeOffset.Parse(expected).UtcDateTime, lead.ReminderDate);
    }

    [Fact]
    public async Task NearbySearchPersistsBusinessesCachesResultsAndQueuesAuditableLeads()
    {
        using var db = CreateDb();
        var owner = Guid.NewGuid();
        var provider = new Mock<INearbySearchService>();
        provider.Setup(p => p.SearchNearbyAsync("cafe", 10, 20, 5)).ReturnsAsync(new[]
        {
            new Business { Name = "Provider Cafe", GooglePlaceId = "provider-1", Latitude = 10, Longitude = 20, Category = "cafe" }
        });
        var search = new SearchController(provider.Object, new UnitOfWork(db), new ConfigurationBuilder().Build())
        { ControllerContext = Controller(db, owner).ControllerContext };
        var result = Assert.IsType<OkObjectResult>(await search.SearchNearby("cafe", 10, 20, 5));
        var business = Assert.Single(Assert.IsAssignableFrom<IEnumerable<Business>>(result.Value));
        Assert.Single(db.Businesses);
        Assert.IsType<OkObjectResult>(await search.SearchNearby("cafe", 10, 20, 5));
        provider.Verify(p => p.SearchNearbyAsync("cafe", 10, 20, 5), Times.Once);
        Assert.Equal(2, db.SearchHistories.Count());
        Assert.IsType<CreatedAtActionResult>(await Controller(db, owner).CreateLead(new() { BusinessId = business.Id }));
        var analysis = new WebsiteAnalysisService(new UnitOfWork(db), new HttpClient(),
            new ConfigurationBuilder().Build(), NullLogger<WebsiteAnalysisService>.Instance);
        await analysis.AnalyzeWebsiteAsync(business.Id);
        Assert.Single(db.WebsiteAnalyses);
        Assert.True(Assert.Single(db.LeadScores).FinalScore > 0);
    }

    private sealed class ProviderHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request));
    }

    [Theory]
    [InlineData("cafe", "amenity")]
    [InlineData("restaurant", "amenity")]
    [InlineData("pharmacy", "amenity")]
    [InlineData("school", "amenity")]
    [InlineData("bakery", "shop")]
    [InlineData("supermarket", "shop")]
    [InlineData("electronics", "shop")]
    [InlineData("travel_agency", "shop")]
    public async Task StandardCategoriesUseProviderTagsInsteadOfNameGuesses(string category, string tag)
    {
        string? query = null;
        using var http = new HttpClient(new ProviderHandler(request =>
        {
            query = Uri.UnescapeDataString(request.RequestUri!.Query);
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"elements\":[]}") };
        }));
        var results = await new OverpassSearchService(http).SearchNearbyAsync(category, 10, 20, 5);
        Assert.Empty(results);
        Assert.Contains($"[\"{tag}\"=\"{category}\"]", query);
        Assert.DoesNotContain("[\"name\"", query);
    }

    [Fact]
    public async Task FailedSearchReturnsUnavailableWithoutCachingEmptyResults()
    {
        using var db = CreateDb();
        var provider = new Mock<INearbySearchService>();
        provider.Setup(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>()))
            .ThrowsAsync(new HttpRequestException("provider offline"));
        var search = new SearchController(provider.Object, new UnitOfWork(db), new ConfigurationBuilder().Build())
        { ControllerContext = Controller(db, Guid.NewGuid()).ControllerContext };
        Assert.Equal(503, Assert.IsType<ObjectResult>(await search.SearchNearby("cafe", 10, 20, 5)).StatusCode);
        Assert.Empty(db.ApiCaches);
    }

    [Fact]
    public async Task OverpassFallsBackFromHtmlProviderFailureToValidJson()
    {
        var hosts = new List<string>();
        using var http = new HttpClient(new ProviderHandler(request =>
        {
            hosts.Add(request.RequestUri!.Host);
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(
                hosts.Count == 1 ? "<html>provider temporarily unavailable</html>" : "{\"elements\":[]}") };
        }));
        Assert.Empty(await new OverpassSearchService(http).SearchNearbyAsync("cafe", 10, 20, 5));
        Assert.Equal(new[] { "maps.vk.com", "overpass.private.coffee" }, hosts);
    }

    [Fact]
    public async Task GoogleProviderErrorsFallBackToOverpass()
    {
        using var googleHttp = new HttpClient(new ProviderHandler(_ => new(System.Net.HttpStatusCode.OK)
        { Content = new StringContent("{\"status\":\"REQUEST_DENIED\",\"results\":[]}") }));
        var overpassCalls = 0;
        using var osmHttp = new HttpClient(new ProviderHandler(_ =>
        {
            overpassCalls++;
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"elements\":[]}") };
        }));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Google:ApiKey"] = "test-key" }).Build();
        var dispatcher = new NearbySearchDispatcher(new OverpassSearchService(osmHttp), new GooglePlacesSearchService(googleHttp, config), config);
        Assert.Empty(await dispatcher.SearchNearbyAsync("cafe", 10, 20, 5));
        Assert.Equal(1, overpassCalls);
    }

    [Fact]
    public async Task SmtpPasswordResetDeliveryRequiresHostAndFromConfiguration()
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        var unconfigured = new SmtpPasswordResetDelivery(emptyConfig);
        Assert.False(unconfigured.IsAvailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unconfigured.SendAsync("user@example.com", "token123"));

        var configured = new SmtpPasswordResetDelivery(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PasswordReset:Smtp:Host"] = "smtp.example.com",
            ["PasswordReset:Smtp:From"] = "noreply@example.com",
        }).Build());
        Assert.True(configured.IsAvailable);
    }

    [Fact]
    public async Task OverpassSupportsAllBusinessesAndFreeTextCommercialKeywords()
    {
        var queries = new List<string>();
        using var http = new HttpClient(new ProviderHandler(request =>
        {
            queries.Add(Uri.UnescapeDataString(request.RequestUri!.Query));
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"elements\":[]}") };
        }));

        var service = new OverpassSearchService(http);
        Assert.Empty(await service.SearchNearbyAsync("all", 10, 20, 5));
        Assert.Contains("[\"shop\"][\"name\"]", queries[0]);
        Assert.Contains("[\"office\"][\"name\"]", queries[0]);

        queries.Clear();
        Assert.Empty(await service.SearchNearbyAsync("furniture", 10, 20, 5));
        Assert.Contains("[\"shop\"~\"furniture\",i]", queries[0]);
        Assert.Contains("[\"shop\"][\"name\"~\"furniture\",i]", queries[0]);
    }

    [Fact]
    public void AuthControllerDisablesPublicRegistrationAndPasswordResetEndpoints()
    {
        var methods = typeof(AuthController).GetMethods().Select(m => m.Name).ToHashSet();
        Assert.DoesNotContain("Register", methods);
        Assert.DoesNotContain("ForgotPassword", methods);
        Assert.DoesNotContain("ResetPassword", methods);
        Assert.Contains("Login", methods);
        Assert.Contains("Refresh", methods);
        Assert.Contains("Revoke", methods);
        Assert.Contains("GetMe", methods);
    }

    [Fact]
    public async Task CompanySeedingPreservesExistingAdminPasswordAndUnknownRevenue()
    {
        using var db = CreateDb();
        var admin = new User { Email = "admin@aifinder.com", FirstName = "Test", LastName = "Admin", PasswordHash = "existing-hash", Role = UserRole.Admin };
        db.Users.Add(admin);
        db.Leads.Add(new Lead { Status = LeadStatus.Won, AssignedUserId = admin.Id, Business = new Business { Name = "Won business" } });
        await db.SaveChangesAsync();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CompanySeed:AdminPassword"] = "UnusedSeedPassword123!" }).Build();
        await CompanyUserSeeder.EnsureCompanyUsersAsync(db, new PasswordHasher(), config);
        Assert.Equal("existing-hash", admin.PasswordHash);
        var controller = new LeadController(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>()) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()), new Claim(ClaimTypes.Role, "Admin") }, "Test"))
        } } };
        var summary = Assert.IsType<OkObjectResult>(await controller.GetDashboardSummary());
        var data = JsonSerializer.SerializeToElement(summary.Value);
        Assert.Equal(1, data.GetProperty("clients").GetInt32());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("revenue").ValueKind);
    }

    [Fact]
    public async Task CompanyUserSeederAndCompanyContextIsolateNeorizAndEmblingo()
    {
        using var db = CreateDb();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CompanySeed:EmblingoPassword"] = "TestEmblingoPass123!",
            ["CompanySeed:NeorizPassword"] = "TestNeorizPass123!",
        }).Build();

        await CompanyUserSeeder.EnsureCompanyUsersAsync(db, new PasswordHasher(), config);
        var users = await db.Users.ToListAsync();
        Assert.Equal(5, users.Count);
        Assert.Equal(3, users.Count(u => u.CompanySlug == CompanyCatalog.Emblingo));
        Assert.Equal(2, users.Count(u => u.CompanySlug == CompanyCatalog.Neoriz));

        // Company-locked user cannot spoof another company via X-Company-Id
        var emblingoUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "User"),
            new Claim("company", CompanyCatalog.Emblingo),
        }, "Test"));
        var spoofRequest = new DefaultHttpContext().Request;
        spoofRequest.Headers[CompanyContext.HeaderName] = CompanyCatalog.Neoriz;
        Assert.Equal(CompanyCatalog.Emblingo, CompanyContext.ResolveCompany(emblingoUser, spoofRequest));
        Assert.False(CompanyContext.IsMainAdmin(emblingoUser));

        // Main Admin (Admin role + empty company claim) can switch between Neoriz and Emblingo
        var mainAdmin = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Admin"),
            new Claim("company", string.Empty),
        }, "Test"));
        Assert.True(CompanyContext.IsMainAdmin(mainAdmin));
        var switchReq = new DefaultHttpContext().Request;
        switchReq.Headers[CompanyContext.HeaderName] = CompanyCatalog.Emblingo;
        Assert.Equal(CompanyCatalog.Emblingo, CompanyContext.ResolveCompany(mainAdmin, switchReq));
        switchReq.Headers[CompanyContext.HeaderName] = CompanyCatalog.Neoriz;
        Assert.Equal(CompanyCatalog.Neoriz, CompanyContext.ResolveCompany(mainAdmin, switchReq));
    }

    [Fact]
    public async Task LeadDetailsAndWritesUseSameCompanyScopeAsLists()
    {
        using var db = CreateDb();
        var userId = Guid.NewGuid();
        var own = new Lead { CompanySlug = "neoriz", AssignedUserId = Guid.NewGuid(), Business = new Business { Name = "Team lead" } };
        var foreign = new Lead { CompanySlug = "emblingo", AssignedUserId = userId, Business = new Business { Name = "Other company" } };
        db.Leads.AddRange(own, foreign);
        await db.SaveChangesAsync();
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "User"), new Claim("company", "neoriz")
        }, "Test")) };
        var controller = new LeadController(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>()) { ControllerContext = new ControllerContext { HttpContext = http } };
        Assert.IsType<OkObjectResult>(await controller.GetLeadById(own.Id));
        Assert.IsType<OkObjectResult>(await controller.UpdateNotes(own.Id, new() { Notes = "Team follow-up" }));
        http.Request.Headers[CompanyContext.HeaderName] = "emblingo";
        Assert.IsType<NotFoundObjectResult>(await controller.GetLeadById(foreign.Id));
        Assert.IsType<NotFoundObjectResult>(await controller.SetReminder(foreign.Id, new() { ReminderDate = DateTime.UtcNow }));
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "Admin") }, "Test"));
        http.Request.Headers[CompanyContext.HeaderName] = "neoriz";
        Assert.IsType<NotFoundObjectResult>(await controller.GetLeadById(foreign.Id));
        http.Request.Headers[CompanyContext.HeaderName] = "emblingo";
        Assert.IsType<OkObjectResult>(await controller.GetLeadById(foreign.Id));
    }

    [Fact]
    public async Task ManualClientCreateAndEditDetailsAreScopedToCompany()
    {
        using var db = CreateDb();
        var userId = Guid.NewGuid();
        var controller = new LeadController(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                        new Claim(ClaimTypes.Role, "User"),
                        new Claim("company", CompanyCatalog.Emblingo),
                    }, "Test"))
                }
            }
        };

        var created = Assert.IsType<CreatedAtActionResult>(await controller.CreateManualLead(new()
        {
            Name = "Emblingo Direct Client",
            Category = "Retail",
            Phone = "+91 9876543210",
            Status = LeadStatus.Won,
        }));
        var lead = Assert.IsType<Lead>(created.Value);
        Assert.Equal(CompanyCatalog.Emblingo, lead.CompanySlug);
        Assert.Equal(LeadStatus.Won, lead.Status);

        Assert.IsType<OkObjectResult>(await controller.UpdateDetails(lead.Id, new()
        {
            Name = "Emblingo Direct Client Updated",
            Category = "Ecommerce",
            City = "Kochi",
        }));
        var saved = await db.Leads.Include(l => l.Business).SingleAsync(l => l.Id == lead.Id);
        Assert.Equal("Emblingo Direct Client Updated", saved.Business.Name);
        Assert.Equal("Kochi", saved.Business.City);
    }
}
