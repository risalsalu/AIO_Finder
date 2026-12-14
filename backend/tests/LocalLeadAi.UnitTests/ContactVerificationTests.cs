using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;

namespace LocalLeadAi.UnitTests;

public class ContactVerificationTests
{
    private sealed class Provider(string json) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.Equal("places.googleapis.com", request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    [Theory]
    [InlineData("OPERATIONAL", "+91 81483 40688", "Example Stay", "Matched")]
    [InlineData("OPERATIONAL", "+91 63815 91646", "Example Stay", "Conflict")]
    [InlineData("CLOSED_PERMANENTLY", "+91 63815 91646", "Example Stay", "Closed")]
    [InlineData("CLOSED_TEMPORARILY", "+91 81483 40688", "Example Stay", "Unconfirmed")]
    [InlineData("OPERATIONAL", "+91 81483 40688", "Different Stay", "Unconfirmed")]
    public async Task ProviderChecksPreserveOriginalPhoneAndPersistEvidence(string status, string phone, string name, string expected)
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var owner = Guid.NewGuid();
        var lead = new Lead { AssignedUserId = owner, CompanySlug = "neoriz", Business = new Business { Name = "Example Stay", Phone = "+91 81483 40688", Latitude = 9.5, Longitude = 76.3 } };
        db.Leads.Add(lead); await db.SaveChangesAsync();
        var controller = new LeadController(new UnitOfWork(db), Mock.Of<IBackgroundJobClient>(), db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, owner.ToString()), new Claim("company", "neoriz"), new Claim(ClaimTypes.Role, "User") }, "Test")) } }
        };
        var json = JsonSerializer.Serialize(new { places = new[] { new { displayName = new { text = name }, location = new { latitude = 9.5, longitude = 76.3 }, businessStatus = status, internationalPhoneNumber = phone, googleMapsUri = "https://maps.google.com/?cid=test" } } });
        var provider = new Provider(json);
        var clients = new Mock<IHttpClientFactory>(); clients.Setup(c => c.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(provider, false));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Google:ApiKey"] = "test-key" }).Build();
        var response = Assert.IsType<OkObjectResult>(await controller.VerifyContact(lead.Id, db, config, clients.Object));
        var result = Assert.IsType<ContactVerification>(response.Value);
        Assert.Equal(expected, result.State);
        Assert.Equal("+91 81483 40688", lead.Business.Phone);
        Assert.Single(await db.ApiCaches.ToListAsync());
        Assert.NotNull(result.CheckedAt);
        if (expected == "Closed") Assert.True(BusinessQuality.PermanentlyClosed(lead.Business.BusinessStatus));
        var details = Assert.IsType<OkObjectResult>(await controller.GetLeadById(lead.Id));
        Assert.Equal(expected, Assert.IsType<Lead>(details.Value).Business.ContactVerification?.State);
        // Editing the number invalidates the proof on the next read.
        lead.Business.Phone = "+91 90000 00000";
        lead.Business.ContactVerification = null;
        await db.SaveChangesAsync();
        await controller.GetLeadById(lead.Id);
        Assert.Null(lead.Business.ContactVerification);
    }
}
