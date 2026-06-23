using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Hangfire;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Interfaces;

namespace LocalLeadAi.Infrastructure.Services;

public class LeadRefreshService : ILeadRefreshService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBackgroundJobClient _backgroundJobs;
    private readonly ILogger<LeadRefreshService> _logger;

    public LeadRefreshService(
        IUnitOfWork unitOfWork,
        IBackgroundJobClient backgroundJobs,
        ILogger<LeadRefreshService> logger)
    {
        _unitOfWork = unitOfWork;
        _backgroundJobs = backgroundJobs;
        _logger = logger;
    }

    public async Task RefreshAllLeadsAsync()
    {
        _logger.LogInformation("Scheduled lead refresh job started at {Time}", DateTime.UtcNow);
        
        var leads = await _unitOfWork.Leads.ListAllAsync();
        _logger.LogInformation("Found {Count} leads to refresh.", leads.Count);

        foreach (var lead in leads)
        {
            _logger.LogInformation("Queuing audit refresh job for LeadId: {LeadId}, BusinessId: {BusinessId}", lead.Id, lead.BusinessId);
            _backgroundJobs.Enqueue<IWebsiteAnalysisService>(x => x.AnalyzeWebsiteAsync(lead.BusinessId));
        }

        _logger.LogInformation("Scheduled lead refresh job successfully enqueued all tasks.");
        await Task.CompletedTask;
    }
}
