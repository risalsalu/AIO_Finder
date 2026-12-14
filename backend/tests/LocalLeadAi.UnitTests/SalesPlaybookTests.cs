using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.UnitTests;

public class SalesPlaybookTests
{
    [Fact]
    public void MissingAuditDoesNotBecomeWebsiteDefect()
    {
        var result = SalesPlaybook.Draft(new Business { Name = "Shop", Website = "https://example.com", Category = "retail" }, "Neoriz Solutions");
        Assert.Equal("Discovery Call", result.RecommendedService);
        Assert.DoesNotContain("didn't detect", result.WhatsappPitch);
        Assert.Contains("Neoriz Solutions", result.WhatsappPitch);
    }

    [Fact]
    public void MissingWebsiteIsQualifiedAsListingGap()
    {
        var result = SalesPlaybook.Draft(new Business { Name = "Cafe", Category = "cafe" }, "Emblingo Technologies");
        Assert.Equal("Website Development", result.RecommendedService);
        Assert.Contains("Do you have a current website you could share?", result.WhatsappPitch);
        Assert.Contains("Emblingo Technologies", result.WhatsappPitch);
    }

    [Fact]
    public void SavedHttpsGapTakesPriorityOverCategoryFit()
    {
        var result = SalesPlaybook.Draft(new Business { Name = "Cafe", Category = "cafe", Website = "http://example.com", WebsiteAnalysis = new() { HasHttps = false } }, "Neoriz Solutions");
        Assert.Equal("Website Redesign & SSL/Mobile Fix", result.RecommendedService);
        Assert.Contains("HTTPS", result.SalesHook);
    }

    [Theory]
    [InlineData("restaurant", "Restaurant POS")]
    [InlineData("dental clinic", "WhatsApp Automation")]
    [InlineData("logistics", "Custom Software")]
    [InlineData("fitness", "Mobile App")]
    public void CategoryFitAsksRatherThanInventingNeed(string category, string service)
    {
        var result = SalesPlaybook.Draft(new Business { Name = "Business", Category = category, Website = "https://example.com" }, "Neoriz Solutions");
        Assert.Equal(service, result.RecommendedService);
        Assert.Contains("?", result.WhatsappPitch);
    }
}
