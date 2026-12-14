using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Services;

namespace LocalLeadAi.Api.Services;

// Templates deliberately keep external text out of instructions and never infer missing audit results.
public static class SalesPlaybook
{
    public static AgentLeadPitchResult Draft(Business business, string company)
    {
        var audit = business.WebsiteAnalysis;
        var category = business.Category?.ToLowerInvariant() ?? "";
        var service = "Discovery Call";
        var evidence = "No specific service need is confirmed in the saved facts.";
        var offer = "Could we have a quick chat about any website or software work you are planning?";
        if (string.IsNullOrWhiteSpace(business.Website))
        {
            service = "Website Development";
            evidence = "No website is listed in the saved business record; confirm this with the owner.";
            offer = "We do not have a website recorded for your business. Do you have a current website you could share?";
        }
        else if (audit != null && (!audit.HasHttps || (!audit.MobileFriendly && !audit.Responsive)))
        {
            service = "Website Redesign & SSL/Mobile Fix";
            evidence = "The saved audit did not detect " + (!audit.HasHttps ? "HTTPS" : "a mobile layout signal") + $" (audit: {audit.AnalyzedAt:yyyy-MM-dd}). Verify the current site before quoting.";
            offer = "Our saved website check didn't detect " + (!audit.HasHttps ? "HTTPS" : "a mobile layout signal") + ". Would you be open to a quick review to confirm whether an update is needed?";
        }
        else if (Matches(category, "restaurant", "cafe", "café", "bakery"))
        {
            service = "Restaurant POS";
            evidence = "The saved category suggests a POS conversation; the current billing setup is unknown.";
            offer = "How do you currently handle billing and orders? We can help with a restaurant POS if you're looking to update your setup.";
        }
        else if (Matches(category, "clinic", "salon", "spa", "dental", "service"))
        {
            service = "WhatsApp Automation";
            evidence = "The saved category suggests enquiry or booking fit; booking volume and current tools are unknown.";
            offer = "Do you handle enquiries or bookings on WhatsApp? We can help automate replies and booking steps if that would be useful.";
        }
        else if (Matches(category, "wholesale", "logistic", "manufactur"))
        {
            service = "Custom Software";
            evidence = "The saved category suggests an operations conversation; workflow needs are unconfirmed.";
            offer = "Are there any order, stock or operations tasks you'd like to simplify? We build software around the way your team works.";
        }
        else if (Matches(category, "delivery", "fitness", "gym", "membership"))
        {
            service = "Mobile App";
            evidence = "The saved category suggests possible repeat-use app fit; demand and requirements are unconfirmed.";
            offer = "Would an app for your customers' bookings or repeat visits be useful? We can discuss whether it fits your business.";
        }
        var message = $"Hi {business.Name}, we're {company}. Are you currently operating, and is this the right contact for website or software enquiries?\n{offer}\nWould a short call suit you?";
        return new(evidence, service, message, $"{service} for {business.Name}", message, $"Hi, is this {business.Name}? I'm calling from {company}. {offer}", "saved-facts-templates");
    }

    private static bool Matches(string value, params string[] terms) => terms.Any(value.Contains);
}
