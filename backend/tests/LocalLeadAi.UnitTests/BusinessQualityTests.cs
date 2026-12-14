using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Api.Services;

namespace LocalLeadAi.UnitTests;

public class BusinessQualityTests
{
    [Theory]
    [InlineData("CLOSED_PERMANENTLY", true)]
    [InlineData("Permanently closed", true)]
    [InlineData("CLOSED_TEMPORARILY", false)]
    [InlineData("Closed", false)]
    [InlineData(null, false)]
    public void ClosureDoesNotConfuseOutsideOpeningHours(string? value, bool expected)
        => Assert.Equal(expected, BusinessQuality.PermanentlyClosed(value));

    [Theory]
    [InlineData("+91 81483 40688", "08148340688", true)]
    [InlineData("+91 81483 40688", "8148340688", true)]
    [InlineData("+91 81483 40688", "+91 63815 91646", false)]
    [InlineData("", "", false)]
    [InlineData("8148340688;6381591646", "8148340688", false)]
    public void PhoneComparisonPreservesConflicts(string left, string right, bool expected)
        => Assert.Equal(expected, BusinessQuality.PhonesMatch(left, right));

    [Fact]
    public void ClosedListingCannotBeRankedOrImportedFromOldSnapshot()
    {
        var business = new Business { Name = "Closed stay", BusinessStatus = "CLOSED_PERMANENTLY", GooglePlaceId = "osm-node-4745636327", Phone = "+91 8148340688", City = "Alappuzha", Category = "hotel" };
        Assert.Null(DiscoveryRanking.Source(business));
        Assert.Null(DiscoveryRanking.Rank(business, null, "Any"));
        Assert.False(DiscoveryRanking.IsDailyWebsiteCandidate(business));
        Assert.True(SalesWorkspace.Suppressed(new Lead { Business = business }));
    }

    [Fact]
    public void MissingWebsiteDraftAsksRatherThanAssertingAbsence()
    {
        var draft = SalesPlaybook.Draft(new Business { Name = "Example stay" }, "Neoriz Solutions");
        Assert.Contains("We do not have a website recorded", draft.WhatsappPitch);
        Assert.Contains("Are you currently operating", draft.WhatsappPitch);
        Assert.DoesNotContain("does not have a website", draft.WhatsappPitch);
    }
}
