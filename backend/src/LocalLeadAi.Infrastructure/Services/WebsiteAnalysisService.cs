using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using HtmlAgilityPack;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;

namespace LocalLeadAi.Infrastructure.Services;

public class WebsiteAnalysisService : IWebsiteAnalysisService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<WebsiteAnalysisService> _logger;

    public WebsiteAnalysisService(
        IUnitOfWork unitOfWork,
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<WebsiteAnalysisService> logger)
    {
        _unitOfWork = unitOfWork;
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
        
        _httpClient.Timeout = TimeSpan.FromSeconds(10);
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
    }

    public async Task AnalyzeWebsiteAsync(Guid businessId)
    {
        _logger.LogInformation("Starting website analysis for business: {BusinessId}", businessId);
        
        var business = await _unitOfWork.Businesses.GetWithDetailsAsync(businessId);
        if (business == null)
        {
            _logger.LogWarning("Business {BusinessId} not found for analysis", businessId);
            return;
        }

        if (DemoBusinesses.IsUnchangedFixture(business))
        {
            _logger.LogInformation("Skipping live audit of unchanged demo fixture {BusinessId}", businessId);
            return;
        }

        var analysis = business.WebsiteAnalysis ?? new WebsiteAnalysis { BusinessId = businessId };
        var leadScore = business.LeadScore ?? new LeadScore { BusinessId = businessId };
        
        var weights = LoadWeights();

        // 1. If business has no website
        if (string.IsNullOrWhiteSpace(business.Website))
        {
            _logger.LogInformation("Business has no website. Scoring max deficiency.");
            
            analysis.HasHttps = false;
            analysis.HasSsl = false;
            analysis.MobileFriendly = false;
            analysis.Responsive = false;
            analysis.PageSpeedScore = null;
            analysis.WebsiteQualityScore = 0;
            analysis.AnalyzedAt = DateTime.UtcNow;

            leadScore.FinalScore = weights.NoWebsiteWeight + weights.NoHttpsWeight + weights.NoResponsiveWeight + weights.MissingContactWeight + weights.NoSocialWeight;
            
            var details = new Dictionary<string, double>
            {
                { "No Website", weights.NoWebsiteWeight },
                { "No HTTPS (Website missing)", weights.NoHttpsWeight },
                { "No Mobile Responsiveness (Website missing)", weights.NoResponsiveWeight },
                { "Missing Contact Info (Website missing)", weights.MissingContactWeight },
                { "No Social Links (Website missing)", weights.NoSocialWeight }
            };
            leadScore.ScoringDetails = JsonSerializer.Serialize(details);
            leadScore.CalculatedAt = DateTime.UtcNow;

            await SaveAnalysisAndScoreAsync(business, analysis, leadScore);
            return;
        }

        // 2. Fetch and Analyze website
        var url = business.Website.Trim();
        if (!url.StartsWith("http://") && !url.StartsWith("https://"))
        {
            url = "https://" + url; // Assume secure by default
        }

        bool hasHttps = url.StartsWith("https://");
        bool hasSsl = false;
        bool responsive = false;
        bool mobileFriendly = false;
        string? seoTitle = null;
        string? seoDesc = null;
        string? favicon = null;
        string? contactForm = null;
        string? detectedEmail = null;
        string? whatsapp = null;
        var socialsList = new List<string>();
        var techList = new List<string>();

        try
        {
            using var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            // Record the observed destination, including HTTP/HTTPS redirects.
            url = response.RequestMessage?.RequestUri?.AbsoluteUri ?? url;
            hasHttps = new Uri(url).Scheme == Uri.UriSchemeHttps;
            hasSsl = hasHttps;

            var html = await response.Content.ReadAsStringAsync();
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            // Responsive & Mobile checks
            var viewport = doc.DocumentNode.SelectSingleNode("//meta[@name='viewport']");
            if (viewport != null)
            {
                var contentAttr = viewport.GetAttributeValue("content", "");
                if (contentAttr.Contains("width=device-width"))
                {
                    responsive = true;
                    mobileFriendly = true;
                }
            }

            // SEO Metadata
            var titleNode = doc.DocumentNode.SelectSingleNode("//title");
            seoTitle = titleNode?.InnerText?.Trim();

            var descNode = doc.DocumentNode.SelectSingleNode("//meta[@name='description']");
            seoDesc = descNode?.GetAttributeValue("content", "")?.Trim();

            // Favicon
            var favNode = doc.DocumentNode.SelectSingleNode("//link[@rel='icon' or @rel='shortcut icon']");
            var favHref = favNode?.GetAttributeValue("href", "");
            if (!string.IsNullOrEmpty(favHref))
            {
                favicon = ResolveUrl(url, favHref);
            }
            else
            {
                favicon = ResolveUrl(url, "/favicon.ico");
            }

            // Links (socials, contacts, emails)
            var links = doc.DocumentNode.SelectNodes("//a[@href]");
            if (links != null)
            {
                foreach (var link in links)
                {
                    var href = link.GetAttributeValue("href", "").Trim();
                    
                    // Email
                    if (href.StartsWith("mailto:"))
                    {
                        detectedEmail = href.Replace("mailto:", "").Split('?')[0].Trim();
                    }

                    // WhatsApp
                    if (href.Contains("wa.me") || href.Contains("api.whatsapp.com/send"))
                    {
                        whatsapp = ExtractWhatsAppNumber(href);
                    }

                    // Contact Page Form link
                    if (contactForm == null && (href.Contains("contact") || href.Contains("support") || href.Contains("help") || href.Contains("about")))
                    {
                        contactForm = ResolveUrl(url, href);
                    }

                    // Social links
                    if (href.Contains("facebook.com")) socialsList.Add(href);
                    if (href.Contains("instagram.com")) socialsList.Add(href);
                    if (href.Contains("twitter.com") || href.Contains("x.com")) socialsList.Add(href);
                    if (href.Contains("linkedin.com")) socialsList.Add(href);
                    if (href.Contains("youtube.com")) socialsList.Add(href);
                }
            }

            // Parse text content for raw emails if mailto is missing
            if (string.IsNullOrEmpty(detectedEmail))
            {
                var emailRegex = new Regex(@"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}");
                var match = emailRegex.Match(html);
                if (match.Success)
                {
                    detectedEmail = match.Value;
                }
            }

            // Tech stack detection
            if (html.Contains("wp-content") || html.Contains("wp-includes")) techList.Add("WordPress");
            if (html.Contains("shopify.theme") || html.Contains("cdn.shopify.com")) techList.Add("Shopify");
            if (html.Contains("wix.com") || html.Contains("static.wixstatic.com")) techList.Add("Wix");
            if (html.Contains("squarespace.com")) techList.Add("Squarespace");
            if (html.Contains("next/static") || html.Contains("_next/data")) techList.Add("Next.js");
            if (html.Contains("react")) techList.Add("React");

        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed crawling website: {Url}", url);
            // A failed fetch supplies no new evidence. Keep the previous saved audit intact.
            throw new HttpRequestException("Website audit could not fetch the site; saved audit results were preserved.", ex);
        }

        // Calculate Quality Score (100 base)
        double qualityScore = 100;
        if (!hasHttps) qualityScore -= 15;
        if (!responsive) qualityScore -= 20;
        if (socialsList.Count == 0) qualityScore -= 15;
        if (string.IsNullOrEmpty(detectedEmail) && string.IsNullOrEmpty(business.Phone)) qualityScore -= 20;
        if (string.IsNullOrEmpty(seoTitle) || string.IsNullOrEmpty(seoDesc)) qualityScore -= 15;
        if (string.IsNullOrEmpty(favicon)) qualityScore -= 15;
        analysis.WebsiteQualityScore = Math.Max(0, qualityScore);

        // Update analysis details
        analysis.HasHttps = hasHttps;
        analysis.HasSsl = hasSsl;
        analysis.MobileFriendly = mobileFriendly;
        analysis.Responsive = responsive;
        analysis.PageSpeedScore = null; // No performance measurement was run by this analyzer.
        analysis.ContactFormUrl = contactForm;
        analysis.DetectedEmail = detectedEmail;
        analysis.WhatsAppNumber = whatsapp;
        analysis.SocialLinks = socialsList.Count > 0 ? string.Join(";", socialsList.Distinct()) : null;
        analysis.SeoTitle = seoTitle;
        analysis.SeoDescription = seoDesc;
        analysis.FaviconUrl = favicon;
        analysis.DetectedTechStack = techList.Count > 0 ? string.Join(", ", techList.Distinct()) : null;
        analysis.AnalyzedAt = DateTime.UtcNow;

        // Calculate Lead Opportunity Deficiency Score (0-100)
        double scoreVal = 0.0;
        var scoreDetails = new Dictionary<string, double>();

        if (!hasHttps)
        {
            scoreVal += weights.NoHttpsWeight;
            scoreDetails.Add("No HTTPS/SSL", weights.NoHttpsWeight);
        }

        if (!responsive)
        {
            scoreVal += weights.NoResponsiveWeight;
            scoreDetails.Add("Poor Mobile Experience", weights.NoResponsiveWeight);
        }

        bool missingContact = string.IsNullOrEmpty(detectedEmail) && string.IsNullOrEmpty(business.Phone);
        if (missingContact)
        {
            scoreVal += weights.MissingContactWeight;
            scoreDetails.Add("Missing Contact Information", weights.MissingContactWeight);
        }

        bool missingSocials = socialsList.Count == 0;
        if (missingSocials)
        {
            scoreVal += weights.NoSocialWeight;
            scoreDetails.Add("No Social Media Presence", weights.NoSocialWeight);
        }

        bool lowRating = business.Rating > 0 && business.Rating < 4.0;
        if (lowRating)
        {
            scoreVal += weights.LowRatingWeight;
            scoreDetails.Add("Low Customer Rating", weights.LowRatingWeight);
        }

        leadScore.FinalScore = scoreVal;
        leadScore.ScoringDetails = JsonSerializer.Serialize(scoreDetails);
        leadScore.CalculatedAt = DateTime.UtcNow;

        await SaveAnalysisAndScoreAsync(business, analysis, leadScore);
    }

    private async Task SaveAnalysisAndScoreAsync(Business business, WebsiteAnalysis analysis, LeadScore leadScore)
    {
        business.WebsiteAnalysis = analysis;
        business.LeadScore = leadScore;
        
        await _unitOfWork.CompleteAsync();
    }

    private LeadScoringWeights LoadWeights()
    {
        var weights = new LeadScoringWeights();
        var section = _configuration.GetSection("ScoringWeights");
        if (section.Exists())
        {
            weights.NoWebsiteWeight = double.Parse(section["NoWebsite"] ?? "30");
            weights.NoHttpsWeight = double.Parse(section["NoHttps"] ?? "15");
            weights.NoResponsiveWeight = double.Parse(section["NoResponsive"] ?? "15");
            weights.MissingContactWeight = double.Parse(section["MissingContact"] ?? "20");
            weights.NoSocialWeight = double.Parse(section["NoSocial"] ?? "10");
            weights.LowRatingWeight = double.Parse(section["LowRating"] ?? "10");
        }
        return weights;
    }

    private string ResolveUrl(string baseUri, string relativeUri)
    {
        try
        {
            var baseVal = new Uri(baseUri);
            var resolved = new Uri(baseVal, relativeUri);
            return resolved.ToString();
        }
        catch
        {
            return relativeUri;
        }
    }

    private string? ExtractWhatsAppNumber(string href)
    {
        // Extracts digits from wa.me links
        var match = Regex.Match(href, @"\d+");
        return match.Success ? match.Value : null;
    }
}
