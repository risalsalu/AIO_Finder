using System;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Domain.Interfaces;

public interface IUnitOfWork : IDisposable
{
    IUserRepository Users { get; }
    IBusinessRepository Businesses { get; }
    ILeadRepository Leads { get; }
    IRepository<WebsiteAnalysis> WebsiteAnalyses { get; }
    IRepository<LeadScore> LeadScores { get; }
    IRepository<LeadTimeline> LeadTimelines { get; }
    ISearchHistoryRepository SearchHistories { get; }
    IRepository<LocationHistory> LocationHistories { get; }
    IRepository<ApiCache> ApiCaches { get; }
    
    Task<int> CompleteAsync();
}
