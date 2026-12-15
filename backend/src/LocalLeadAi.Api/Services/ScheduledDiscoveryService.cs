using System.Text.Json;
using Hangfire;
using LocalLeadAi.Application.DTOs.Discovery;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Services;

public class ScheduledDiscoveryService : IScheduledDiscoveryService
{
    public const string RecurringJobId = "daily-potential-leads-discovery";
    public const string ConfigCacheKey = "scheduled-discovery:config";
    public const string RunsCacheKey = "scheduled-discovery:runs";
    public const string LeadsCacheKey = "scheduled-discovery:leads";

    private static readonly SemaphoreSlim RunLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly INearbySearchService _nearbySearch;
    private readonly IRecurringJobManager _recurringJobs;
    private readonly ILogger<ScheduledDiscoveryService> _logger;
    private readonly DailyQualificationService _qualification;
    private readonly LocalLeadAi.Infrastructure.Services.LocalAgentClient? _publicAgent;

    public static readonly ScheduledDiscoveryHub[] KeralaHubs =
    [
        new("Thiruvananthapuram", "Kerala", "Kerala", 8.5241, 76.9366, 12),
        new("Kochi", "Kerala", "Kerala", 9.9312, 76.2673, 12),
        new("Kozhikode", "Kerala", "Kerala", 11.2588, 75.7804, 12),
        new("Thrissur", "Kerala", "Kerala", 10.5276, 76.2144, 10),
        new("Kannur", "Kerala", "Kerala", 11.8745, 75.3704, 10),
        new("Kollam", "Kerala", "Kerala", 8.8932, 76.6141, 10),
        new("Palakkad", "Kerala", "Kerala", 10.7867, 76.6548, 10),
        new("Malappuram", "Kerala", "Kerala", 11.0510, 76.0711, 10),
        new("Kottayam", "Kerala", "Kerala", 9.5916, 76.5222, 10),
        new("Alappuzha", "Kerala", "Kerala", 9.4981, 76.3388, 10),
        new("Kasaragod", "Kerala", "Kerala", 12.4996, 74.9869, 10),
        new("Pathanamthitta", "Kerala", "Kerala", 9.2648, 76.7870, 10),
        new("Thodupuzha (Idukki)", "Kerala", "Kerala", 9.8959, 76.7184, 10),
        new("Kalpetta (Wayanad)", "Kerala", "Kerala", 11.6103, 76.0828, 10)
    ];

    public static readonly ScheduledDiscoveryHub[] IndiaHubs =
    [
        new("Mumbai", "Maharashtra", "India", 19.0760, 72.8777, 15),
        new("Delhi", "Delhi", "India", 28.6139, 77.2090, 15),
        new("Bengaluru", "Karnataka", "India", 12.9716, 77.5946, 15),
        new("Hyderabad", "Telangana", "India", 17.3850, 78.4867, 15),
        new("Chennai", "Tamil Nadu", "India", 13.0827, 80.2707, 15),
        new("Kolkata", "West Bengal", "India", 22.5726, 88.3639, 15),
        new("Pune", "Maharashtra", "India", 18.5204, 73.8567, 12),
        new("Ahmedabad", "Gujarat", "India", 23.0225, 72.5714, 12),
        new("Jaipur", "Rajasthan", "India", 26.9124, 75.7873, 12),
        new("Lucknow", "Uttar Pradesh", "India", 26.8467, 80.9462, 12),
        new("Surat", "Gujarat", "India", 21.1702, 72.8311, 12),
        new("Kochi", "Kerala", "India", 9.9312, 76.2673, 12),
        new("Thiruvananthapuram", "Kerala", "India", 8.5241, 76.9366, 12),
        new("Kozhikode", "Kerala", "India", 11.2588, 75.7804, 12),
        new("Coimbatore", "Tamil Nadu", "India", 11.0168, 76.9558, 12),
        new("Madurai", "Tamil Nadu", "India", 9.9252, 78.1198, 10),
        new("Chandigarh", "Chandigarh", "India", 30.7333, 76.7794, 12),
        new("Indore", "Madhya Pradesh", "India", 22.7196, 75.8577, 12),
        new("Bhopal", "Madhya Pradesh", "India", 23.2599, 77.4126, 10),
        new("Nagpur", "Maharashtra", "India", 21.1458, 79.0882, 12),
        new("Visakhapatnam", "Andhra Pradesh", "India", 17.6868, 83.2185, 12),
        new("Patna", "Bihar", "India", 25.5941, 85.1376, 10),
        new("Bhubaneswar", "Odisha", "India", 20.2961, 85.8245, 10),
        new("Guwahati", "Assam", "India", 26.1445, 91.7362, 10),
        new("Vadodara", "Gujarat", "India", 22.3072, 73.1812, 10),
        new("Nashik", "Maharashtra", "India", 19.9975, 73.7898, 10),
        new("Ludhiana", "Punjab", "India", 30.9010, 75.8573, 10),
        new("Varanasi", "Uttar Pradesh", "India", 25.3176, 82.9739, 10),
        new("Ranchi", "Jharkhand", "India", 23.3441, 85.3096, 10),
        new("Agra", "Uttar Pradesh", "India", 27.1767, 78.0081, 10)
    ];

    public ScheduledDiscoveryService(
        AppDbContext db,
        INearbySearchService nearbySearch,
        IRecurringJobManager recurringJobs,
        ILogger<ScheduledDiscoveryService> logger,
        DailyQualificationService qualification,
        LocalLeadAi.Infrastructure.Services.LocalAgentClient? publicAgent = null)
    {
        _db = db;
        _nearbySearch = nearbySearch;
        _recurringJobs = recurringJobs;
        _logger = logger;
        _qualification = qualification;
        _publicAgent = publicAgent;
    }

    public static string NormalizeRegion(string? region) =>
        string.Equals(region?.Trim(), "India", StringComparison.OrdinalIgnoreCase) ? "India" : "Kerala";

    public static ScheduledDiscoveryHub[] GetHubsForRegion(string region) =>
        NormalizeRegion(region) == "India" ? IndiaHubs : KeralaHubs;

    public static TimeZoneInfo ResolveTimeZone(string? preferredId = null)
    {
        var candidates = new[] { preferredId, "India Standard Time", "Asia/Kolkata" }
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct();
        foreach (var id in candidates)
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id!); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
    }

    public async Task<ScheduledDiscoveryConfig> GetConfigAsync()
    {
        var entry = await _db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == ConfigCacheKey);
        if (entry == null) return new ScheduledDiscoveryConfig();
        try
        {
            var saved = JsonSerializer.Deserialize<ScheduledDiscoveryConfig>(entry.ResponseJson, JsonOptions)
                ?? new ScheduledDiscoveryConfig();
            return saved with { Hour = 9, Minute = 0, ContactableOnly = true, Service = "Any" };
        }
        catch (JsonException)
        {
            return new ScheduledDiscoveryConfig();
        }
    }

    public async Task<ScheduledDiscoveryConfig> UpdateConfigAsync(UpdateScheduledDiscoveryConfigRequest request)
    {
        var region = NormalizeRegion(request.Region);
        var service = string.IsNullOrWhiteSpace(request.Service) ? "Any" : request.Service.Trim();
        if (!DiscoveryRanking.ValidService(service))
            throw new ArgumentException("Unsupported target service.");

        var categories = (request.Categories ?? [])
            .Select(c => c.Trim().ToLowerInvariant())
            .Where(c => !string.IsNullOrWhiteSpace(c) && c.Length <= 60)
            .Distinct()
            .Take(15)
            .ToArray();

        if (categories.Length == 0)
            categories = new ScheduledDiscoveryConfig().Categories;

        var config = new ScheduledDiscoveryConfig
        {
            Enabled = request.Enabled,
            Region = region,
            Hour = 9,
            Minute = 0,
            TimeZoneId = "India Standard Time",
            Service = "Any",
            MinScore = Math.Clamp(request.MinScore, 0, 100),
            ContactableOnly = true,
            Categories = categories,
            UpdatedAt = DateTime.UtcNow
        };

        await UpsertCacheAsync(ConfigCacheKey, config, DateTime.UtcNow.AddYears(5));
        SyncRecurringJob(config);
        return config;
    }

    public void SyncRecurringJob(ScheduledDiscoveryConfig config)
    {
        if (!config.Enabled)
        {
            _recurringJobs.RemoveIfExists(RecurringJobId);
            return;
        }

        var cron = "0 9 * * *";
        var tz = ResolveTimeZone(config.TimeZoneId);
        _recurringJobs.AddOrUpdate<IScheduledDiscoveryService>(
            RecurringJobId,
            s => s.RunScheduledDiscoveryAsync(null, false, CancellationToken.None),
            cron,
            new RecurringJobOptions { TimeZone = tz });
    }

    public async Task<ScheduledDiscoveryRunSummary> RunScheduledDiscoveryAsync(
        string? regionOverride = null,
        bool manualTrigger = false,
        CancellationToken cancellationToken = default)
    {
        var config = await GetConfigAsync();
        if (!manualTrigger && !config.Enabled)
        {
            var skippedNow = DateTime.UtcNow;
            return new ScheduledDiscoveryRunSummary(
                Guid.NewGuid(), config.Region, "Scheduled", "Skipped (Disabled)",
                skippedNow, skippedNow, 0, 0, 0, 0, 0);
        }

        if (!await RunLock.WaitAsync(0, cancellationToken))
        {
            var busyNow = DateTime.UtcNow;
            return new ScheduledDiscoveryRunSummary(
                Guid.NewGuid(), NormalizeRegion(regionOverride ?? config.Region),
                manualTrigger ? "Manual" : "Scheduled", "AlreadyRunning",
                busyNow, busyNow, 0, 0, 0, 0, 0, "Another scheduled discovery run is currently in progress.");
        }

        var runId = Guid.NewGuid();
        var startedAt = DateTime.UtcNow;
        var region = NormalizeRegion(regionOverride ?? config.Region);
        var hubs = GetHubsForRegion(region);
        var categories = config.Categories.Length > 0 ? config.Categories : new ScheduledDiscoveryConfig().Categories;

        int hubsSucceeded = 0;
        int hubsFailed = 0;
        int totalScanned = 0;
        string? lastError = null;

        var potentialByBusinessId = new Dictionary<Guid, ScheduledPotentialLeadRecord>();

        try
        {
        // Do not recycle recently delivered prospects or businesses already in either CRM.
        var deliveredIds = (await _db.Leads.Select(l => l.BusinessId).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var previous in await GetRecentRunsAsync(30))
        {
            var snapshot = await GetRunSnapshotAsync(previous.RunId);
            if (snapshot != null) deliveredIds.UnionWith(snapshot.Leads.Select(l => l.BusinessId));
        }

            foreach (var hub in hubs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                bool hubHadSuccess = false;
                bool hubHadFailure = false;

                foreach (var category in categories)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        IReadOnlyList<Business> discovered;
                        try { discovered = await _nearbySearch.SearchNearbyAsync(category, hub.Latitude, hub.Longitude, hub.RadiusKm); }
                        catch (HttpRequestException) when (_publicAgent != null)
                        { discovered = await _publicAgent.DiscoverPublicAsync(category, hub.Name.Split(" (")[0], cancellationToken); }
                        hubHadSuccess = true;
                        totalScanned += discovered.Count;

                        var savedBusinesses = await PersistDiscoveredBusinessesAsync(discovered, hub, cancellationToken);
                        foreach (var business in savedBusinesses)
                        {
                            if (deliveredIds.Contains(business.Id)) continue;
                            if (!DailyQualificationService.DiscoveryCandidate(business)) continue;
                            var ranked = DiscoveryRanking.Rank(business, null, DiscoveryRanking.DailyService(business));
                            if (ranked == null) continue;
                            if (config.ContactableOnly && !ranked.HasContact) continue;

                            var record = new ScheduledPotentialLeadRecord(
                                business.Id,
                                region,
                                hub.Name,
                                hub.State,
                                category,
                                ranked.Recommended.Service,
                                ranked.Recommended.Score,
                                ranked.Recommended.Confidence,
                                ranked.HasContact,
                                DateTime.UtcNow);

                            if (!potentialByBusinessId.TryGetValue(business.Id, out var existing) ||
                                record.RecommendedScore > existing.RecommendedScore)
                            {
                                potentialByBusinessId[business.Id] = record;
                            }
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        hubHadFailure = true;
                        lastError = ex.Message;
                        _logger.LogWarning(ex, "Scheduled discovery failed for hub {Hub} category {Category}", hub.Name, category);
                    }
                }

                if (hubHadSuccess) hubsSucceeded++;
                else if (hubHadFailure) hubsFailed++;
            }

            var candidates = potentialByBusinessId.Values.OrderByDescending(l => l.RecommendedScore)
                .ThenBy(l => l.HubName).ThenBy(l => l.BusinessId).Take(DailyQualificationService.CandidateLimit).ToArray();
            await _qualification.SaveCandidatesAsync(candidates, cancellationToken);
            var ids = candidates.Select(c => c.BusinessId).ToArray();
            var businesses = await _db.Businesses.Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, cancellationToken);
            var qualified = new List<ScheduledPotentialLeadRecord>();
            var verificationPending = 0;
            var checkedCount = 0;
            await _qualification.ProgressAsync("Running", candidates.Length, 0, cancellationToken);
            foreach (var candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var proof = await _qualification.QualifyAsync(businesses[candidate.BusinessId], cancellationToken);
                await _qualification.ProgressAsync("Running", candidates.Length, ++checkedCount, cancellationToken);
                if (proof.Status == "Review") verificationPending++;
                if (proof.Status != "Shortlisted" || proof.Score < config.MinScore) continue;
                qualified.Add(candidate with { RecommendedService = proof.Service!, RecommendedScore = proof.Score, Confidence = "Medium" });
            }

            var completedAt = DateTime.UtcNow;
            await _qualification.ProgressAsync("Completed", candidates.Length, checkedCount, cancellationToken);
            if (verificationPending > 0) lastError = $"{verificationPending} candidates held for verification review. " + lastError;
            var status = hubsSucceeded == 0 && hubsFailed > 0
                ? "Failed"
                : hubsFailed > 0 || verificationPending > 0
                    ? "CompletedWithWarnings"
                    : "Completed";

            var capturedLeads = qualified
                .OrderByDescending(l => l.RecommendedScore)
                .ThenBy(l => l.HubName)
                .ThenBy(l => l.BusinessId)
                .Take(20)
                .ToArray();

            var summary = new ScheduledDiscoveryRunSummary(
                runId,
                region,
                manualTrigger ? "Manual" : "Scheduled",
                status,
                startedAt,
                completedAt,
                hubs.Length,
                hubsSucceeded,
                hubsFailed,
                totalScanned,
                capturedLeads.Length,
                status == "Completed" ? null : lastError);

            await SaveRunAsync(new ScheduledDiscoveryRunSnapshot(summary, capturedLeads));
            return summary;
        }
        finally
        {
            RunLock.Release();
        }
    }

    public async Task<IReadOnlyList<ScheduledDiscoveryRunSummary>> GetRecentRunsAsync(int limit = 15)
    {
        var entry = await _db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == RunsCacheKey);
        if (entry == null) return [];
        try
        {
            var runs = JsonSerializer.Deserialize<List<ScheduledDiscoveryRunSummary>>(entry.ResponseJson, JsonOptions) ?? [];
            return runs.OrderByDescending(r => r.StartedAt).Take(Math.Clamp(limit, 1, 50)).ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public async Task<ScheduledDiscoveryRunSnapshot?> GetRunSnapshotAsync(Guid runId)
    {
        var key = $"scheduled-discovery:run:{runId}";
        var entry = await _db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == key);
        if (entry == null) return null;
        try
        {
            return JsonSerializer.Deserialize<ScheduledDiscoveryRunSnapshot>(entry.ResponseJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<ScheduledPotentialLeadRecord>> GetAllCapturedRecordsAsync()
    {
        var entry = await _db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == LeadsCacheKey);
        if (entry == null) return [];
        try
        {
            return JsonSerializer.Deserialize<List<ScheduledPotentialLeadRecord>>(entry.ResponseJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private async Task<List<Business>> PersistDiscoveredBusinessesAsync(IReadOnlyList<Business> discovered, ScheduledDiscoveryHub hub, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await PersistDiscoveredBatchAsync(discovered, hub, ct); }
            catch (DbUpdateException e) when (attempt < 2 && e.InnerException is Npgsql.PostgresException { SqlState: "23505", ConstraintName: "IX_Businesses_GooglePlaceId" })
            {
                // A concurrent search may have saved the same provider ID. Reload
                // it instead of carrying failed inserts into every later hub.
                _db.ChangeTracker.Clear();
            }
            catch
            {
                _db.ChangeTracker.Clear();
                throw;
            }
        }
    }

    private async Task<List<Business>> PersistDiscoveredBatchAsync(IReadOnlyList<Business> discovered, ScheduledDiscoveryHub hub, CancellationToken ct)
    {
        var saved = new List<Business>();
        if (discovered.Count == 0) return saved;

        var placeIds = discovered
            .Where(b => !string.IsNullOrWhiteSpace(b.GooglePlaceId))
            .Select(b => b.GooglePlaceId!)
            .Distinct()
            .ToArray();

        var existingByPlaceId = await _db.Businesses
            .Include(b => b.WebsiteAnalysis)
            .Where(b => b.GooglePlaceId != null && placeIds.Contains(b.GooglePlaceId))
            .ToDictionaryAsync(b => b.GooglePlaceId!, ct);

        foreach (var item in discovered)
        {
            if (string.IsNullOrWhiteSpace(item.GooglePlaceId) || string.IsNullOrWhiteSpace(item.Name))
                continue;

            if (existingByPlaceId.TryGetValue(item.GooglePlaceId, out var existing))
            {
                if (string.IsNullOrWhiteSpace(existing.Phone) && !string.IsNullOrWhiteSpace(item.Phone)) existing.Phone = item.Phone;
                if (string.IsNullOrWhiteSpace(existing.Website) && !string.IsNullOrWhiteSpace(item.Website)) existing.Website = item.Website;
                if (string.IsNullOrWhiteSpace(existing.Email) && !string.IsNullOrWhiteSpace(item.Email)) existing.Email = item.Email;
                if (string.IsNullOrWhiteSpace(existing.City)) existing.City = item.City ?? hub.Name;
                if (string.IsNullOrWhiteSpace(existing.State)) existing.State = item.State ?? hub.State;
                if (string.IsNullOrWhiteSpace(existing.Country)) existing.Country = "India";
                existing.UpdatedAt = DateTime.UtcNow;
                saved.Add(existing);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(item.City)) item.City = hub.Name;
                if (string.IsNullOrWhiteSpace(item.State)) item.State = hub.State;
                if (string.IsNullOrWhiteSpace(item.Country)) item.Country = "India";
                _db.Businesses.Add(item);
                existingByPlaceId[item.GooglePlaceId] = item;
                saved.Add(item);
            }
        }

        await _db.SaveChangesAsync(ct);
        return saved;
    }

    private async Task SaveRunAsync(ScheduledDiscoveryRunSnapshot snapshot)
    {
        await UpsertCacheAsync($"scheduled-discovery:run:{snapshot.Summary.RunId}", snapshot, DateTime.UtcNow.AddDays(30));

        var runs = (await GetRecentRunsAsync(50)).ToList();
        runs.Insert(0, snapshot.Summary);
        await UpsertCacheAsync(RunsCacheKey, runs.Take(30).ToArray(), DateTime.UtcNow.AddDays(90));

        var allLeads = new Dictionary<Guid, ScheduledPotentialLeadRecord>();
        foreach (var lead in snapshot.Leads)
        {
            if (!allLeads.TryGetValue(lead.BusinessId, out var current) ||
                lead.DiscoveredAt >= current.DiscoveredAt ||
                lead.RecommendedScore > current.RecommendedScore)
            {
                allLeads[lead.BusinessId] = lead;
            }
        }

        var consolidated = allLeads.Values
            .OrderByDescending(l => l.DiscoveredAt)
            .ThenByDescending(l => l.RecommendedScore)
            .Take(5000)
            .ToArray();

        await UpsertCacheAsync(LeadsCacheKey, consolidated, DateTime.UtcNow.AddDays(90));
    }

    private async Task UpsertCacheAsync<T>(string key, T payload, DateTime expiresAt)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var entry = await _db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == key);
        if (entry == null)
        {
            _db.ApiCaches.Add(new ApiCache
            {
                CacheKey = key,
                ResponseJson = json,
                ExpiresAt = expiresAt
            });
        }
        else
        {
            entry.ResponseJson = json;
            entry.ExpiresAt = expiresAt;
            entry.UpdatedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
    }
}
