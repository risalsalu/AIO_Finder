using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hangfire;
using LocalLeadAi.Application.DTOs.Discovery;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Services;

public record DailyCheck(string Step, string State, string Detail);
public record DailyQualification(Guid BusinessId, string Fingerprint, DateTime CheckedAt, string Status,
    bool BusinessVerified, bool ContactVerified, string WebsiteState, string? Website,
    string? Service, int Score, string[] Evidence, string[] Sources, DailyCheck[] Checks,
    string BuyingInterest = "Unconfirmed");
public record DailyBusinessEvidence(string State, string Message, string? Phone = null, string? Website = null, string? SourceUrl = null);
public interface IDailyEvidenceSource
{
    Task<DailyBusinessEvidence> VerifyBusinessAsync(Business business, CancellationToken ct);
    Task<AgentContactResult> DiscoverWebsiteAsync(Business business, CancellationToken ct);
    Task<AgentAuditResult> AuditAsync(Business business, CancellationToken ct);
}

public class DailyQualificationService(AppDbContext db, IDailyEvidenceSource source)
{
    public const string CandidatesKey = "daily-qualification:candidates";
    public const string BatchKey = "daily-qualification:batch";
    public const int CandidateLimit = 60;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly SemaphoreSlim VerificationGate = new(1, 1);
    public static string Key(Guid id) => $"daily-qualification:{id}";

    public static string Fingerprint(Business b) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new { b.Id, b.Name, b.City, b.Address, b.Category, b.Subcategory, b.Phone, b.Email,
            b.Website, b.BusinessStatus, b.GooglePlaceId, b.GoogleMapsUrl, b.Latitude, b.Longitude }))));

    public static bool Current(Business b, DailyQualification? proof) => proof != null && proof.BusinessId == b.Id &&
        proof.Fingerprint == Fingerprint(b) && proof.CheckedAt >= DateTime.UtcNow.AddDays(-1) && proof.CheckedAt <= DateTime.UtcNow.AddMinutes(1);

    public static bool DiscoveryCandidate(Business b) => DiscoveryRanking.Source(b) != null &&
        DiscoveryRanking.DailyWebsiteFit(b) != null && !string.IsNullOrWhiteSpace(b.City) &&
        (BusinessQuality.NormalizePhone(b.Phone).Length > 0 || !string.IsNullOrWhiteSpace(b.Email) && System.Net.Mail.MailAddress.TryCreate(b.Email, out _));

    public static RankedListing? Rank(Business b, DailyQualification? proof, Lead? lead = null)
    {
        if (!Current(b, proof) || proof!.Status != "Shortlisted" || !proof.BusinessVerified || !proof.ContactVerified ||
            proof.Service is not ("Website" or "WebsiteRedesign") || !DiscoveryCandidate(b)) return null;
        var ranked = DiscoveryRanking.Rank(b, lead, proof.Service);
        if (ranked == null) return null;
        var opportunity = new Controllers.ServiceOpportunity(proof.Service, proof.Score, "Medium", proof.Evidence,
            "Does the owner want help with this website need, and what is their budget and timeline?");
        return ranked with { Business = ranked.Business with { Website = proof.Website }, Recommended = opportunity,
            Opportunities = [opportunity] };
    }

    public static async Task<Dictionary<Guid, DailyQualification>> ReadAsync(AppDbContext db, IEnumerable<Business> businesses)
    {
        var byId = businesses.GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.First());
        var keys = byId.Keys.Select(Key).ToArray();
        var rows = await db.ApiCaches.AsNoTracking().Where(c => keys.Contains(c.CacheKey) && c.ExpiresAt > DateTime.UtcNow).ToListAsync();
        var result = new Dictionary<Guid, DailyQualification>();
        foreach (var row in rows)
        {
            try
            {
                var proof = JsonSerializer.Deserialize<DailyQualification>(row.ResponseJson, Json);
                if (proof != null && byId.TryGetValue(proof.BusinessId, out var b) && Current(b, proof)) result[b.Id] = proof;
            }
            catch (JsonException) { }
        }
        return result;
    }

    public static async Task<ScheduledPotentialLeadRecord[]> CandidatesAsync(AppDbContext db)
    {
        var row = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == CandidatesKey && c.ExpiresAt > DateTime.UtcNow);
        try { return row == null ? [] : JsonSerializer.Deserialize<ScheduledPotentialLeadRecord[]>(row.ResponseJson, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    public async Task SaveCandidatesAsync(ScheduledPotentialLeadRecord[] records, CancellationToken ct = default)
    {
        var existing = await CandidatesAsync(db);
        var combined = existing.Concat(records).GroupBy(r => r.BusinessId)
            .Select(g => g.OrderByDescending(r => r.DiscoveredAt).First()).ToArray();
        await SaveAsync(CandidatesKey, combined, DateTime.UtcNow.AddDays(30), ct);
    }

    public Task ProgressAsync(string status, int total, int completed, CancellationToken ct = default) =>
        SaveAsync(BatchKey, new { status, total, completed }, DateTime.UtcNow.AddDays(7), ct);

    private async Task SaveAsync<T>(string key, T value, DateTime expires, CancellationToken ct)
    {
        var row = await db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == key, ct);
        if (row == null) { row = new ApiCache { CacheKey = key }; db.ApiCaches.Add(row); }
        row.ResponseJson = JsonSerializer.Serialize(value, Json); row.ExpiresAt = expires; row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<DailyQualification> QualifyAsync(Business b, CancellationToken ct = default, bool refresh = false)
    {
        await VerificationGate.WaitAsync(ct);
        try { return await QualifyCoreAsync(b, ct, refresh); }
        finally { VerificationGate.Release(); }
    }

    private async Task<DailyQualification> QualifyCoreAsync(Business b, CancellationToken ct, bool refresh)
    {
        if (!refresh && (await ReadAsync(db, [b])).TryGetValue(b.Id, out var cached)) return cached;
        var checks = new List<DailyCheck> { new("Discover", "Passed", "Named provider listing with a priority business category and location.") };
        var evidence = new List<string>(); var urls = new List<string>();
        bool businessVerified = false, contactVerified = false;
        string websiteState = "Unconfirmed"; string? website = b.Website;
        async Task<DailyQualification> Finish(string status, string? service = null, int score = 0)
        {
            foreach (var step in new[] { "Verify business", "Find website", "Check contact", "Assess website need" })
                if (!checks.Any(c => c.Step == step)) checks.Add(new(step, "NotCompleted", "Earlier verification needs resolution."));
            checks.Add(new("Shortlist", status == "Shortlisted" ? "Passed" : status, status == "Shortlisted"
                ? "Business identity, contact and website evidence passed. Buying interest still needs owner confirmation."
                : "Held out of the shortlist; review the checks before contacting."));
            var order = new[] { "Discover", "Verify business", "Find website", "Check contact", "Assess website need", "Shortlist" };
            var proof = new DailyQualification(b.Id, Fingerprint(b), DateTime.UtcNow, status, businessVerified, contactVerified,
                websiteState, website, service, score, evidence.Take(10).ToArray(), urls.Where(SafeUrl).Distinct().Take(10).ToArray(),
                checks.OrderBy(c => Array.IndexOf(order, c.Step)).ToArray());
            await SaveAsync(Key(b.Id), proof, proof.CheckedAt.AddDays(1), ct);
            return proof;
        }
        if (!DiscoveryCandidate(b))
        {
            checks[0] = new("Discover", "Excluded", "Priority category, valid public contact, location or provider source is missing, or business is closed.");
            return await Finish("Excluded");
        }
        try
        {
            var provider = await source.VerifyBusinessAsync(b, ct);
            if (SafeUrl(provider.SourceUrl)) urls.Add(provider.SourceUrl!);
            businessVerified = provider.State is "Operational" or "Corroborated";
            checks.Add(new("Verify business", businessVerified ? "Passed" : "Review", provider.Message));
            if (provider.State == "Closed") return await Finish("Excluded");
            if (provider.State is "Ambiguous" or "NotOperational") return await Finish("Review");
            if (SafeUrl(provider.Website)) website = provider.Website;
            if (businessVerified && BusinessQuality.NormalizePhone(provider.Phone).Length > 0 && BusinessQuality.NormalizePhone(b.Phone).Length > 0 &&
                !BusinessQuality.PhonesMatch(b.Phone, provider.Phone))
            {
                checks.Add(new("Check contact", "Conflict", "Saved phone differs from the uniquely matched business provider. No number was changed."));
                return await Finish("Review");
            }
            // The candidate is request-scoped. Never silently overwrite saved website/contact facts.
            var candidate = new Business { Id = b.Id, Name = b.Name, City = b.City, Category = b.Category,
                Phone = b.Phone, Website = website, Rating = b.Rating };
            var found = await source.DiscoverWebsiteAsync(candidate, ct);
            if (found.BusinessId != b.Id || found.CheckedAt < DateTime.UtcNow.AddMinutes(-5))
                throw new InvalidOperationException("Mismatched discovery evidence.");
            urls.AddRange(found.Evidence.Select(e => e.SourceUrl));
            urls.AddRange(found.DiscoverySources ?? []);
            if (found.ClosureDetected) { checks.Add(new("Find website", "Excluded", "Official website contains closure evidence.")); return await Finish("Excluded"); }
            if (found.DiscoveryStatus is "ProviderUnavailable" or "NeedsIdentity" or "Ambiguous")
            {
                checks.Add(new("Find website", "Review", found.Limitation ?? "Website discovery did not resolve a unique official site."));
                return await Finish("Review");
            }
            var hasSite = found.IdentityMatched && SafeUrl(found.Website) && found.DiscoveryStatus is "ExistingWebsiteChecked" or "WebsiteFound";
            if (hasSite)
            {
                website = found.Website; websiteState = "OfficialWebsiteFound";
                businessVerified = true;
                checks[1] = new("Verify business", "Passed", provider.State == "Operational" ? provider.Message : "Business name and city matched on the independently fetched official website; operating status is not independently confirmed.");
                checks.Add(new("Find website", "Passed", "A unique official website matched this business identity."));
                contactVerified = found.State == "WebsiteMatched" && found.Phones.Any(p => BusinessQuality.PhonesMatch(b.Phone, p));
                checks.Add(new("Check contact", contactVerified ? "Passed" : "Review", contactVerified
                    ? "Saved business phone appears on the identity-matched official website. WhatsApp registration is not inferred."
                    : "Official website phone is missing or differs from the saved contact. No contact was changed."));
                if (!contactVerified) return await Finish("Review");
                candidate.Website = website;
                var audit = await source.AuditAsync(candidate, ct);
                if (audit.BusinessId != b.Id || audit.Analysis.AnalyzedAt < DateTime.UtcNow.AddMinutes(-5))
                    throw new InvalidOperationException("Mismatched website assessment.");
                var a = audit.Analysis;
                if (!a.HasHttps) evidence.Add("Fresh official website audit did not detect HTTPS.");
                if (string.IsNullOrWhiteSpace(a.SeoTitle) && string.IsNullOrWhiteSpace(a.SeoDescription))
                    evidence.Add("Fresh official website audit did not detect either a page title or meta description.");
                checks.Add(new("Assess website need", evidence.Count > 0 ? "Passed" : "Excluded", evidence.Count > 0
                    ? "A fresh audit found a concrete website gap. Customer impact and buying interest remain unconfirmed."
                    : "Existing website has no qualifying HTTPS/SEO gap; excluded from website outreach."));
                if (evidence.Count == 0) return await Finish("Excluded");
                evidence.Add(DiscoveryRanking.DailyWebsiteFit(b)!);
                evidence.Add("Need and buying interest require owner confirmation.");
                return await Finish("Shortlisted", "WebsiteRedesign", 15 + (!a.HasHttps ? 20 : 0) +
                    (string.IsNullOrWhiteSpace(a.SeoTitle) ? 10 : 0) + (string.IsNullOrWhiteSpace(a.SeoDescription) ? 10 : 0));
            }
            // A failed fetch or a provider-known URL must never become 'no website'.
            var searched = found.DiscoveryStatus == "NoOfficialWebsite" && found.SearchCompleted && found.FetchFailures == 0 &&
                string.IsNullOrWhiteSpace(website);
            websiteState = searched ? "NotFoundAfterSearch" : "Unconfirmed";
            checks.Add(new("Find website", searched ? "Passed" : "Review", searched
                ? "Completed official website search without fetch failures; no official website was established. Absence is not proven."
                : "Search was incomplete, a URL could not be checked, or an existing website remains unresolved."));
            contactVerified = businessVerified && BusinessQuality.PhonesMatch(b.Phone, provider.Phone);
            checks.Add(new("Check contact", contactVerified ? "Passed" : "Review", contactVerified
                ? "Saved phone matches independently corroborated business evidence. Operating status remains a separate check."
                : "No independent matching business phone established; format alone is not verification."));
            if (!searched || !businessVerified || !contactVerified) return await Finish("Review");
            checks.Add(new("Assess website need", "Passed", "Priority business has a corroborated contact and no official website established after search. Need remains a prospecting signal."));
            evidence.Add("Business identity and public phone corroborated with independent public evidence; operating status and buying interest require confirmation.");
            evidence.Add("No official website established after a completed search; this does not prove there is no website.");
            evidence.Add(DiscoveryRanking.DailyWebsiteFit(b)!);
            evidence.Add("Need and buying interest require owner confirmation.");
            return await Finish("Shortlisted", "Website", 45);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is HttpRequestException or AgentRagException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            checks.Add(new("Assess website need", "Review", "Verification service could not complete. No website absence, closure or contact ownership was inferred."));
            return await Finish("Review");
        }
    }

    public static bool SafeUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && string.IsNullOrEmpty(u.UserInfo);

    [AutomaticRetry(Attempts = 0)]
    public async Task VerifyCurrentAsync(bool refresh = false)
    {
        if (!await Gate.WaitAsync(0)) return;
        try
        {
            var records = (await CandidatesAsync(db)).ToList();
            var old = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == ScheduledDiscoveryService.LeadsCacheKey);
            if (old != null)
            {
                try { records.AddRange(JsonSerializer.Deserialize<ScheduledPotentialLeadRecord[]>(old.ResponseJson, Json) ?? []); }
                catch (JsonException) { }
            }
            var candidates = records.DistinctBy(r => r.BusinessId).Take(CandidateLimit).ToArray();
            await SaveCandidatesAsync(candidates);
            await SaveAsync(BatchKey, new { status = "Running", total = candidates.Length, completed = 0 }, DateTime.UtcNow.AddDays(7), default);
            var ids = candidates.Select(c => c.BusinessId).ToArray();
            var businesses = await db.Businesses.Where(b => ids.Contains(b.Id)).ToListAsync();
            var completed = 0;
            foreach (var b in businesses)
            {
                await QualifyAsync(b, refresh: refresh);
                await SaveAsync(BatchKey, new { status = "Running", total = businesses.Count, completed = ++completed }, DateTime.UtcNow.AddDays(7), default);
            }
            await SaveAsync(BatchKey, new { status = "Completed", total = businesses.Count, completed }, DateTime.UtcNow.AddDays(7), default);
        }
        catch
        {
            await SaveAsync(BatchKey, new { status = "Failed", total = 0, completed = 0 }, DateTime.UtcNow.AddDays(7), default);
            throw;
        }
        finally { Gate.Release(); }
    }
}
