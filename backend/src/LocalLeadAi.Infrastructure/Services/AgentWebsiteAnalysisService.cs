using System.Text.Json;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LocalLeadAi.Infrastructure.Services;

public sealed class AgentWebsiteAnalysisService(
    IUnitOfWork unitOfWork, LocalAgentClient agent, WebsiteAnalysisService builtIn,
    IOptions<LocalAgentOptions> options, ILogger<AgentWebsiteAnalysisService> logger) : IWebsiteAnalysisService
{
    public async Task AnalyzeWebsiteAsync(Guid businessId)
    {
        var business = await unitOfWork.Businesses.GetWithDetailsAsync(businessId);
        if (business == null) return;
        if (DemoBusinesses.IsUnchangedFixture(business))
        {
            logger.LogInformation("Skipping live audit of unchanged demo fixture {BusinessId}", businessId);
            return;
        }
        if (!options.Value.Enabled)
        {
            await builtIn.AnalyzeWebsiteAsync(businessId);
            return;
        }
        // Do not silently fall back when an enabled agent rejects a target or is offline.
        // Hangfire retries failed jobs; existing audit results stay intact.
        var result = await agent.AuditAsync(business);
        var analysis = business.WebsiteAnalysis ?? new WebsiteAnalysis { BusinessId = businessId };
        var source = result.Analysis;
        analysis.HasHttps = source.HasHttps;
        analysis.HasSsl = source.HasSsl;
        analysis.Responsive = source.Responsive;
        analysis.MobileFriendly = source.MobileFriendly;
        analysis.PageSpeedScore = source.PageSpeedScore;
        analysis.ContactFormUrl = source.ContactFormUrl;
        analysis.DetectedEmail = source.DetectedEmail;
        analysis.WhatsAppNumber = source.WhatsAppNumber;
        analysis.SocialLinks = source.SocialLinks;
        analysis.SeoTitle = source.SeoTitle;
        analysis.SeoDescription = source.SeoDescription;
        analysis.FaviconUrl = source.FaviconUrl;
        analysis.DetectedTechStack = source.DetectedTechStack;
        analysis.WebsiteQualityScore = source.WebsiteQualityScore;
        analysis.AnalyzedAt = source.AnalyzedAt.ToUniversalTime();
        var score = business.LeadScore ?? new LeadScore { BusinessId = businessId };
        score.FinalScore = result.LeadScore.FinalScore;
        score.ScoringDetails = JsonSerializer.Serialize(result.LeadScore.ScoringDetails);
        score.CalculatedAt = result.LeadScore.CalculatedAt.ToUniversalTime();
        business.WebsiteAnalysis = analysis;
        business.LeadScore = score;
        await unitOfWork.CompleteAsync();
        logger.LogInformation("Website audit completed through local Python agent for {BusinessId}", businessId);
    }
}
