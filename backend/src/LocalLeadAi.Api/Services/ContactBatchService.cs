using System.Text.Json;
using Hangfire;
using LocalLeadAi.Api.Controllers;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Services;

public record ContactBatchItem(Guid LeadId, string Name, string State = "Queued", string? Website = null, string? Message = null, Guid? ReviewId = null, string? SearchSuggestionsHtml = null, string[]? Sources = null);
public class ContactBatchRun
{
    public Guid RunId { get; set; } = Guid.NewGuid();
    public string Company { get; set; } = "";
    public Guid ActorId { get; set; }
    public bool OwnerOnly { get; set; }
    public string Status { get; set; } = "Queued";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public string? ProviderNotice { get; set; }
    public ContactBatchItem[] Items { get; set; } = [];
}

public class ContactBatchService(AppDbContext db, LocalAgentClient agent)
{
    private static readonly SemaphoreSlim StartGate = new(1,1);
    private static string Key(string company) => $"contact-batch:{company}";
    public async Task<ContactBatchRun?> Read(string company)
    {
        var row = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == Key(company));
        return row == null ? null : JsonSerializer.Deserialize<ContactBatchRun>(row.ResponseJson);
    }
    public async Task<ContactBatchRun> Start(string company, Guid actor, bool ownerOnly, Guid[] leadIds, IBackgroundJobClient jobs)
    {
        await StartGate.WaitAsync();
        try
        {
            var row = await db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == Key(company));
            var previous = row == null ? null : JsonSerializer.Deserialize<ContactBatchRun>(row.ResponseJson);
            if (previous?.Status is "Queued" or "Running") return previous;
            var names = await db.Leads.Where(l => leadIds.Contains(l.Id) && l.CompanySlug == company && (!ownerOnly || l.AssignedUserId == actor)).Select(l => new { l.Id, l.Business.Name }).ToListAsync();
            var run = new ContactBatchRun { Company = company, ActorId = actor, OwnerOnly = ownerOnly, Items = names.Select(l => new ContactBatchItem(l.Id,l.Name)).ToArray() };
            if (row == null) { row = new ApiCache { CacheKey = Key(company) }; db.ApiCaches.Add(row); }
            row.ResponseJson = JsonSerializer.Serialize(run); row.ExpiresAt = DateTime.UtcNow.AddDays(30);
            await db.SaveChangesAsync();
            try { jobs.Enqueue<ContactBatchService>(service => service.Process(company,run.RunId)); }
            catch { run.Status = "Failed"; run.ProviderNotice = "Background queue is unavailable. Retry the batch."; row.ResponseJson = JsonSerializer.Serialize(run); await db.SaveChangesAsync(); throw; }
            return run;
        }
        finally { StartGate.Release(); }
    }

    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(1800)]
    public async Task Process(string company, Guid runId)
    {
        var row = await db.ApiCaches.FirstAsync(c => c.CacheKey == Key(company));
        var run = JsonSerializer.Deserialize<ContactBatchRun>(row.ResponseJson)!;
        if (run.RunId != runId || run.Status == "Completed") return;
        run.Status = "Running";
        async Task Save() { row.ResponseJson = JsonSerializer.Serialize(run); row.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
        await Save();
        var providerBlocked = false;
        for (var i=0; i<run.Items.Length; i++)
        {
            var item = run.Items[i];
            if (item.State != "Queued" && item.State != "Checking") continue;
            run.Items[i] = item with { State = "Checking" }; await Save();
            try
            {
                var lead = await db.Leads.Include(l => l.Business).FirstOrDefaultAsync(l => l.Id == item.LeadId && l.CompanySlug == company && (!run.OwnerOnly || l.AssignedUserId == run.ActorId));
                if (lead == null) { run.Items[i] = item with { State = "NoAccess", Message = "Lead is no longer accessible." }; await Save(); continue; }
                var b = lead.Business;
                var proofRow = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == $"contact-verification:{b.Id}");
                ContactVerification? proof = null;
                try { if (proofRow != null) proof = JsonSerializer.Deserialize<ContactVerification>(proofRow.ResponseJson); } catch(JsonException) { }
                AgentContactResult result;
                var knownClosed = BusinessQuality.PermanentlyClosed(b.BusinessStatus);
                var needsIdentity = string.IsNullOrWhiteSpace(b.City) || new[] { "nil", "unknown", "n/a" }.Contains(b.City.Trim().ToLowerInvariant()) || new string(b.Name.Where(char.IsLetterOrDigit).ToArray()).Length < 4;
                if (knownClosed || needsIdentity || providerBlocked && string.IsNullOrWhiteSpace(b.Website))
                {
                    result = new(b.Id,"Unconfirmed",[],false,false,[],DateTime.UtcNow,"official-website-evidence",
                        knownClosed ? "Existing CRM flag says permanently closed. No new closure verification was performed; existing exclusion retained." : needsIdentity ? "A distinct business name and city are needed before public website discovery." : run.ProviderNotice,
                        DiscoveryStatus: knownClosed ? "KnownClosed" : needsIdentity ? "NeedsIdentity" : "ProviderUnavailable");
                }
                else
                {
                    result = await agent.DiscoverContactAsync(b, default);
                    if (result.DiscoveryStatus == "ProviderUnavailable") { providerBlocked = true; run.ProviderNotice = result.Limitation; }
                }
                Guid? reviewId = null;
                // Every uncertain result is recorded in the batch; only actionable findings or existing unresolved flags enter review.
                var state = knownClosed ? "KnownClosed" : result.State == "Unconfirmed" ? result.DiscoveryStatus ?? "Unconfirmed" : result.State;
                if (knownClosed || result.State is "Conflict" or "ClosedEvidence" or "WebsiteMatched" || proof?.State == "Conflict")
                {
                    if (knownClosed || proof?.State == "Conflict" && result.State == "Unconfirmed")
                    {
                        result = result with { Limitation = (result.Limitation ?? "") + " Existing reviewed evidence: " + (proof?.Message ?? "Permanently closed CRM flag."), DiscoverySources = proof?.SourceUrl is {} source ? [source] : [] };
                        if (!knownClosed) state = "ConflictNeedsVerification";
                    }
                    var receipt = await LeadController.QueueContactReview(db,lead,result,result.Website ?? "",company,run.ActorId,default);
                    reviewId = receipt.ReviewId;
                }
                run.Items[i] = item with { State = state, Website = result.Website, Message = result.Limitation ?? (result.IdentityMatched ? "Official page name/city matched. Website evidence still requires human review." : "No unique official website established."), ReviewId = reviewId,
                    SearchSuggestionsHtml = result.SearchSuggestionsHtml, Sources = result.DiscoverySources };
            }
            catch (Exception error) when (error is AgentRagException or HttpRequestException or TaskCanceledException)
            { run.Items[i] = item with { State = "Unavailable", Message = "Agent request unavailable. No phone/status changed." }; }
            catch
            {
                // Drop any uncommitted entities from a failed item before saving a resumable result.
                foreach(var entry in db.ChangeTracker.Entries().Where(e => e.Entity != row && e.State is EntityState.Added or EntityState.Modified).ToArray()) entry.State = EntityState.Detached;
                run.Items[i] = item with { State = "Failed", Message = "This item could not be completed. No change was applied; retry after checking service health." };
            }
            await Save();
        }
        run.Status = "Completed"; run.FinishedAt = DateTime.UtcNow; await Save();
    }
}
