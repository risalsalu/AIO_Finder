using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace LocalLeadAi.UnitTests;

public class AssistantTests
{
    private sealed class Handler : HttpMessageHandler
    {
        public List<Guid> Sent { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            foreach (var document in json.RootElement.GetProperty("documents").EnumerateArray()) Sent.Add(document.GetProperty("id").GetGuid());
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new AgentRagAnswer("Grounded answer", [], null,
                Sent.Select(id => new AgentRagSource(id, "Visible lead", "Saved evidence")).ToArray(), "test-model")) };
        }
    }

    private static (AssistantController, Handler) Controller(AppDbContext db, Guid user, bool admin = false)
    {
        var handler = new Handler();
        var client = new LocalAgentClient(new HttpClient(handler), Options.Create(new LocalAgentOptions
        { Enabled = true, ApiKey = new string('s', 40) }), new ConfigurationBuilder().Build());
        return (new AssistantController(db, client) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
        { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, admin ? "Admin" : "User") }, "test")) } } }, handler);
    }

    [Fact]
    public async Task PitchUsesStoredCompanyAndNeverCallsExternalAgent()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var owner = Guid.NewGuid();
        var lead = new Lead { CompanySlug = "emblingo", AssignedUserId = owner, Business = new Business { Name = "Cafe", Category = "cafe" } };
        var hidden = new Lead { AssignedUserId = Guid.NewGuid(), Business = new Business { Name = "Private" } };
        db.Leads.AddRange(lead, hidden);
        await db.SaveChangesAsync();
        var (controller, handler) = Controller(db, owner);
        var response = Assert.IsType<OkObjectResult>(await controller.LeadPitch(new(lead.Id, "Wrong company"), default));
        var pitch = Assert.IsType<AgentLeadPitchResult>(response.Value);
        Assert.Contains("Emblingo Technologies", pitch.WhatsappPitch);
        Assert.DoesNotContain("Wrong company", pitch.WhatsappPitch);
        Assert.IsType<NotFoundObjectResult>(await controller.LeadPitch(new(hidden.Id), default));
        Assert.Empty(handler.Sent);
    }

    [Fact]
    public async Task RetrievalNeverSendsAnotherUsersLeadToAgent()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var owner = Guid.NewGuid();
        var visible = new Lead { AssignedUserId = owner, Business = new Business { Name = "Visible cafe" } };
        var hidden = new Lead { AssignedUserId = Guid.NewGuid(), Notes = "Private unrelated account", Business = new Business { Name = "Hidden cafe" } };
        db.Leads.AddRange(visible, hidden);
        await db.SaveChangesAsync();
        var (controller, handler) = Controller(db, owner);
        Assert.IsType<BadRequestObjectResult>(await controller.Ask(new("Summarize leads", false), default));
        Assert.Empty(handler.Sent);
        Assert.IsType<NotFoundObjectResult>(await controller.Ask(new("Summarize leads", true, hidden.Id), default));
        Assert.Empty(handler.Sent);
        Assert.IsType<OkObjectResult>(await controller.Ask(new("Summarize leads", true), default));
        Assert.Equal(new[] { visible.Id }, handler.Sent);
    }

    [Fact]
    public async Task AdminCanExplicitlyRetrieveAnyLeadButMissingLeadsAreNotInvented()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var lead = new Lead { AssignedUserId = Guid.NewGuid(), Business = new Business { Name = "Cafe" } };
        db.Leads.Add(lead);
        await db.SaveChangesAsync();
        var (controller, handler) = Controller(db, Guid.NewGuid(), true);
        Assert.IsType<OkObjectResult>(await controller.Ask(new("Summarize cafe", true, lead.Id), default));
        Assert.Equal(new[] { lead.Id }, handler.Sent);
        Assert.IsType<NotFoundObjectResult>(await controller.Ask(new("Summarize cafe", true, Guid.NewGuid()), default));
    }

    [Fact]
    public void EvidenceUsesWhitelistedFactsAndLabelsUnmeasuredMetrics()
    {
        var lead = new Lead { Notes = "Follow up", Business = new Business { Name = "Cafe", WebsiteAnalysis = new WebsiteAnalysis { PageSpeedScore = null } } };
        var source = Assert.Single(AssistantController.SelectEvidence(new[] { lead }, "Website"));
        Assert.Contains("PageSpeed: not measured", source.Text);
        Assert.Contains("Opportunity score: not measured", source.Text);
        Assert.DoesNotContain("PasswordHash", source.Text);
    }
}
