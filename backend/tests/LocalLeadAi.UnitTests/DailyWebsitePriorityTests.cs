using LocalLeadAi.Api.Services;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Services;

namespace LocalLeadAi.UnitTests;

public class DailyWebsitePriorityTests
{
    private static Business Listing(string category) => new()
    {
        Name = "Local business", Category = category, City = "Kochi",
        GooglePlaceId = "osm-node-99991", Phone = "+919847011111"
    };

    [Theory]
    [InlineData("dentist")]
    [InlineData("doctors")]
    [InlineData("construction_company")]
    [InlineData("architect")]
    [InlineData("interior_decorator")]
    [InlineData("guest_house")]
    [InlineData("homestay")]
    [InlineData("tutoring")]
    [InlineData("event_management")]
    [InlineData("photographer")]
    [InlineData("plumber")]
    [InlineData("electrician")]
    [InlineData("manufacturer")]
    [InlineData("wholesale")]
    public void PriorityCategoriesRequireWebsiteEvidenceAndKeepConfidenceHonest(string category)
    {
        var business = Listing(category);
        var ranked = DiscoveryRanking.RankDaily(business);
        Assert.NotNull(ranked);
        Assert.Equal("Website", ranked.Recommended.Service);
        Assert.Equal(45, ranked.Recommended.Score);
        Assert.Equal("Low", ranked.Recommended.Confidence);
        Assert.Contains(ranked.Recommended.Evidence, e => e.Contains("confirm the owner's"));
        business.Website = "https://example.com";
        Assert.Null(DiscoveryRanking.RankDaily(business));
        business.WebsiteAnalysis = new WebsiteAnalysis { HasHttps = false, AnalyzedAt = DateTime.UtcNow };
        Assert.Equal("WebsiteRedesign", DiscoveryRanking.RankDaily(business)!.Recommended.Service);
    }

    [Theory]
    [InlineData("restaurant")]
    [InlineData("salon")]
    [InlineData("bakery")]
    [InlineData("supermarket")]
    [InlineData("logistics")]
    [InlineData("mobile_phone")]
    public void UnrelatedCategoriesCannotQualifyUsingBusinessName(string category)
    {
        var business = Listing(category);
        business.Name = "Clinic Hotel Architect Wedding Manufacturer";
        Assert.Null(DiscoveryRanking.RankDaily(business));
    }

    [Fact]
    public void PriorityCategoryDoesNotBypassContactClosureOrAuditFreshness()
    {
        var business = Listing("clinic");
        business.Phone = null;
        Assert.Null(DiscoveryRanking.RankDaily(business));
        business.Email = "owner@example.com";
        Assert.NotNull(DiscoveryRanking.RankDaily(business));
        business.BusinessStatus = "CLOSED_PERMANENTLY";
        Assert.Null(DiscoveryRanking.RankDaily(business));
        business.BusinessStatus = null;
        business.Website = "https://example.com";
        business.WebsiteAnalysis = new WebsiteAnalysis { HasHttps = false, AnalyzedAt = DateTime.UtcNow.AddDays(-31) };
        Assert.Null(DiscoveryRanking.RankDaily(business));
    }

    [Theory]
    [InlineData("builder", "construction_company")]
    [InlineData("architect", "architect")]
    [InlineData("interior designer", "interior_decorator")]
    [InlineData("wedding services", "wedding_planner")]
    [InlineData("event management", "event_management")]
    [InlineData("home services", "plumber|electrician")]
    [InlineData("manufacturer", "man_made")]
    public void PrioritySearchUsesProviderCategoryTags(string category, string expected)
    {
        using var http = new HttpClient();
        var service = new OverpassSearchService(http);
        var method = typeof(OverpassSearchService).GetMethod("BuildOverpassQuery", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var query = (string)method.Invoke(service, [category, 10.0, 20.0, 12000.0])!;
        Assert.Contains(expected, query);
        Assert.DoesNotContain("[\"name\"~", query);
    }

    [Fact]
    public void ProviderCategoryWinsOverRequestedSearchCategory()
    {
        using var http = new HttpClient();
        var service = new OverpassSearchService(http);
        var method = typeof(OverpassSearchService).GetMethod("ParseOverpassResponse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        const string json = """
            {"elements":[{"type":"node","id":123,"lat":10,"lon":20,"tags":{"name":"Local team","craft":"electrician","contact:phone":"+919847011111"}}]}
            """;
        var listings = (List<Business>)method.Invoke(service, [json, "home services"])!;
        var business = Assert.Single(listings);
        Assert.Equal("electrician", business.Category);
        business.City = "Kochi";
        Assert.NotNull(DiscoveryRanking.RankDaily(business));
    }
}
