using LocalLeadAi.Application.DTOs.Discovery;

namespace LocalLeadAi.Application.Interfaces;

public interface IScheduledDiscoveryService
{
    Task<ScheduledDiscoveryConfig> GetConfigAsync();
    Task<ScheduledDiscoveryConfig> UpdateConfigAsync(UpdateScheduledDiscoveryConfigRequest request);
    Task<ScheduledDiscoveryRunSummary> RunScheduledDiscoveryAsync(string? regionOverride = null, bool manualTrigger = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ScheduledDiscoveryRunSummary>> GetRecentRunsAsync(int limit = 15);
    Task<ScheduledDiscoveryRunSnapshot?> GetRunSnapshotAsync(Guid runId);
    Task<IReadOnlyList<ScheduledPotentialLeadRecord>> GetAllCapturedRecordsAsync();
    void SyncRecurringJob(ScheduledDiscoveryConfig config);
}
