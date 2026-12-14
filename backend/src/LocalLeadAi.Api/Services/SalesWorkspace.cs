using System.Globalization;
using System.Text.RegularExpressions;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Api.Services;

public sealed record SalesEvidence(Guid Id, string Title, string Text);
public sealed record SalesCandidate(Guid Id, string Name, string? Category, string? City, string CompanyName,
    string Stage, DateTime? ReminderDate, int Priority, string[] Reasons, string NextAction, SalesEvidence Evidence);
public sealed record SalesDraft(Guid LeadId, string CompanySlug, string CompanyName, string BusinessName, string Kind,
    string Title, string Body, string NextAction, SalesEvidence[] Sources, string Mode = "saved-facts", bool ReviewRequired = true,
    bool OutreachSent = false, bool CrmChanged = false);

public static class SalesWorkspace
{
    public static readonly string[] Services = ["Website Development", "Website Redesign & SSL/Mobile Fix", "WhatsApp Automation", "Restaurant POS", "Custom Software", "Mobile App"];
    public static string Clip(string? text, int max) => string.IsNullOrWhiteSpace(text) ? "Not recorded" : text.Trim()[..Math.Min(text.Trim().Length, max)];
    public static bool Suppressed(Lead lead) => BusinessQuality.PermanentlyClosed(lead.Business.BusinessStatus) || Regex.IsMatch(lead.Notes ?? "", @"\b(do not contact|don't contact|do not call|stop messaging|unsubscribe|not interested)\b", RegexOptions.IgnoreCase);
    public static string Stage(Lead lead) => lead.Status switch {
        LeadStatus.New => "New Lead", LeadStatus.FollowUp => "Follow Up", LeadStatus.MeetingScheduled => "Meeting Scheduled",
        LeadStatus.ProposalSent => "Proposal Sent", _ => lead.Status.ToString()
    };
    public static string NextAction(Lead lead) => lead.Status switch {
        LeadStatus.New => "Review the listing and confirm the business need before first contact.",
        LeadStatus.MeetingScheduled => "Confirm the recorded meeting arrangements with the owner.",
        LeadStatus.ProposalSent => "Ask whether the owner has questions about the proposal already sent.",
        LeadStatus.Negotiation => "Review the recorded scope, pricing questions and outstanding decisions.",
        _ => "Review the latest notes, confirm the next step and choose a suitable follow-up time."
    };
    public static SalesEvidence Evidence(Lead lead)
    {
        var pitch = SalesPlaybook.Draft(lead.Business, CompanyCatalog.DisplayName(lead.CompanySlug));
        return new(lead.Id, Clip(lead.Business.Name, 100),
            $"Business: {Clip(lead.Business.Name, 100)}; category: {Clip(lead.Business.Category, 60)}; city: {Clip(lead.Business.City, 60)}; " +
            $"stage: {Stage(lead)}; reminder UTC: {lead.ReminderDate?.ToString("O") ?? "not recorded"}. " +
            $"Saved signal: {Clip(pitch.SalesHook, 250)} Notes: {Clip(lead.Notes, 600)}");
    }
    public static SalesCandidate[] Rank(IEnumerable<Lead> leads, DateTime now, int limit) => leads
        .Where(l => l.Status is >= LeadStatus.New and <= LeadStatus.Negotiation && !l.Business.IsDemo && !Suppressed(l) && (l.ReminderDate == null || l.ReminderDate <= now))
        .Select(l => {
            var reasons = new List<string>(); var priority = 0;
            if (l.ReminderDate <= now) { priority += 100; reasons.Add($"Follow-up reminder is due (saved UTC: {l.ReminderDate:yyyy-MM-dd HH:mm})."); }
            if (l.Status == LeadStatus.FollowUp) { priority += 30; reasons.Add("CRM stage is Follow Up."); }
            if (l.Status is LeadStatus.ProposalSent or LeadStatus.Negotiation) { priority += 25; reasons.Add($"CRM stage is {Stage(l)}; review the outstanding decision."); }
            if (string.IsNullOrWhiteSpace(l.Business.Website)) { priority += 20; reasons.Add("No website is listed; confirm with the owner."); }
            else if (l.Business.WebsiteAnalysis is { } a && (!a.HasHttps || (!a.MobileFriendly && !a.Responsive))) { priority += 15; reasons.Add("A saved website audit has an HTTPS or mobile-layout signal gap."); }
            if (!string.IsNullOrWhiteSpace(l.Notes)) { priority += 10; reasons.Add("CRM notes are available to personalize the next step."); }
            if ((now - (l.UpdatedAt ?? l.CreatedAt)).TotalDays >= 7) { priority += 5; reasons.Add("The CRM record has not been updated for at least seven days."); }
            if (reasons.Count == 0) reasons.Add("Open CRM lead with no future reminder; confirm requirements before pitching.");
            return new SalesCandidate(l.Id, l.Business.Name, l.Business.Category, l.Business.City, CompanyCatalog.DisplayName(l.CompanySlug),
                Stage(l), l.ReminderDate, priority, reasons.ToArray(), NextAction(l), Evidence(l));
        }).OrderByDescending(l => l.Priority).ThenBy(l => l.ReminderDate ?? DateTime.MaxValue).ThenBy(l => l.Id).Take(limit).ToArray();

    public static SalesDraft FollowUp(Lead lead)
    {
        var company = CompanyCatalog.DisplayName(lead.CompanySlug);
        var pitch = SalesPlaybook.Draft(lead.Business, company);
        var question = lead.Status switch {
            LeadStatus.MeetingScheduled => "Would you like to confirm the meeting arrangements we discussed?",
            LeadStatus.ProposalSent => "Have you had a chance to review the proposal? Happy to answer any questions.",
            LeadStatus.Negotiation => "Are there any scope or pricing questions you'd like us to clarify?",
            _ => "Would you like to discuss the next step, or should we check back another time?"
        };
        var body = lead.Status == LeadStatus.New ? pitch.WhatsappPitch : $"Hi {lead.Business.Name}, we're {company}.\nJust checking in after our earlier contact. {question}";
        return new(lead.Id, lead.CompanySlug, company, lead.Business.Name, "follow-up", $"Follow-up for {lead.Business.Name}", body,
            NextAction(lead), [Evidence(lead)]);
    }

    public static SalesDraft Proposal(Lead lead, string service, string scope, decimal? amount, string currency, string? timeline, string? terms)
    {
        var company = CompanyCatalog.DisplayName(lead.CompanySlug);
        var price = amount.HasValue ? $"{currency} {amount.Value.ToString("0.##", CultureInfo.InvariantCulture)} (entered for this draft)" : "Not quoted — agree pricing before sending.";
        var body = $"{company}\nDRAFT PROPOSAL — FOR REVIEW\n\nPrepared for: {lead.Business.Name}\nService: {service}\n\nPROPOSED SCOPE\n{scope.Trim()}\n\nPRICE\n{price}\n\nDELIVERY ESTIMATE\n{(string.IsNullOrWhiteSpace(timeline) ? "Not agreed." : timeline.Trim())}\n\nPAYMENT & OTHER TERMS\n{(string.IsNullOrWhiteSpace(terms) ? "Not agreed. Confirm taxes, third-party costs, payment schedule and acceptance terms before sending." : terms.Trim())}\n\nNEXT STEP\nReview requirements, scope, pricing, delivery and terms with the owner. This draft has not been sent and does not record acceptance.";
        return new(lead.Id, lead.CompanySlug, company, lead.Business.Name, "proposal", $"{service} proposal for {lead.Business.Name}", body,
            "Review and edit this draft. Send it yourself only after confirming the scope and commercial terms.", [Evidence(lead)]);
    }
}
