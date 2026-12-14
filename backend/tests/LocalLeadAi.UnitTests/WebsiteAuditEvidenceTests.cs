using System.Net;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LocalLeadAi.UnitTests;

public class WebsiteAuditEvidenceTests
{
    private sealed class Handler(bool fail) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (fail) throw new HttpRequestException("Fetch failed");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://example.com/"),
                Content = new StringContent("<html><head><title>Shop</title><meta name='viewport' content='width=device-width'></head></html>")
            });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AuditOnlyPersistsObservedEvidence(bool fail)
    {
        var previous = new WebsiteAnalysis { HasHttps = true, WebsiteQualityScore = 90 };
        var business = new Business { Name = "Shop", Website = "http://example.com", WebsiteAnalysis = previous };
        var unit = new Mock<IUnitOfWork>();
        unit.Setup(u => u.Businesses.GetWithDetailsAsync(business.Id)).ReturnsAsync(business);
        var service = new WebsiteAnalysisService(unit.Object, new HttpClient(new Handler(fail)), new ConfigurationBuilder().Build(), NullLogger<WebsiteAnalysisService>.Instance);
        if (fail)
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => service.AnalyzeWebsiteAsync(business.Id));
            Assert.Same(previous, business.WebsiteAnalysis);
            Assert.Equal(90, previous.WebsiteQualityScore);
            unit.Verify(u => u.CompleteAsync(), Times.Never);
        }
        else
        {
            await service.AnalyzeWebsiteAsync(business.Id);
            Assert.True(business.WebsiteAnalysis.HasHttps);
            Assert.Null(business.WebsiteAnalysis.PageSpeedScore);
            Assert.Null(business.WebsiteAnalysis.DetectedTechStack);
            unit.Verify(u => u.CompleteAsync(), Times.Once);
        }
    }
}
