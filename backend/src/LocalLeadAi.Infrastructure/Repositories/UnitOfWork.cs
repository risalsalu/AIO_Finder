using System;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;

namespace LocalLeadAi.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _context;
    
    private IUserRepository? _users;
    private IBusinessRepository? _businesses;
    private ILeadRepository? _leads;
    private IRepository<WebsiteAnalysis>? _websiteAnalyses;
    private IRepository<LeadScore>? _leadScores;
    private IRepository<LeadTimeline>? _leadTimelines;
    private ISearchHistoryRepository? _searchHistories;
    private IRepository<LocationHistory>? _locationHistories;
    private IRepository<ApiCache>? _apiCaches;

    public UnitOfWork(AppDbContext context)
    {
        _context = context;
    }

    public IUserRepository Users => _users ??= new UserRepository(_context);
    public IBusinessRepository Businesses => _businesses ??= new BusinessRepository(_context);
    public ILeadRepository Leads => _leads ??= new LeadRepository(_context);
    
    public IRepository<WebsiteAnalysis> WebsiteAnalyses => 
        _websiteAnalyses ??= new Repository<WebsiteAnalysis>(_context);
        
    public IRepository<LeadScore> LeadScores => 
        _leadScores ??= new Repository<LeadScore>(_context);
        
    public IRepository<LeadTimeline> LeadTimelines => 
        _leadTimelines ??= new Repository<LeadTimeline>(_context);

    public ISearchHistoryRepository SearchHistories =>
        _searchHistories ??= new SearchHistoryRepository(_context);

    public IRepository<LocationHistory> LocationHistories =>
        _locationHistories ??= new Repository<LocationHistory>(_context);

    public IRepository<ApiCache> ApiCaches =>
        _apiCaches ??= new Repository<ApiCache>(_context);

    public async Task<int> CompleteAsync()
    {
        return await _context.SaveChangesAsync();
    }

    public void Dispose()
    {
        _context.Dispose();
        GC.SuppressFinalize(this);
    }
}
