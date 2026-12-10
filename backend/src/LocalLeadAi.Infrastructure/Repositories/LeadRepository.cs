using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;

namespace LocalLeadAi.Infrastructure.Repositories;

public class LeadRepository : Repository<Lead>, ILeadRepository
{
    public LeadRepository(AppDbContext context) : base(context)
    {
    }

    public async Task<Lead?> GetWithDetailsAsync(Guid id)
    {
        return await _context.Leads
            .Include(l => l.Business)
                .ThenInclude(b => b.WebsiteAnalysis)
            .Include(l => l.Business)
                .ThenInclude(b => b.LeadScore)
            .Include(l => l.AssignedUser)
            .Include(l => l.Timelines.OrderByDescending(t => t.CreatedAt))
                .ThenInclude(t => t.PerformedByUser)
            .FirstOrDefaultAsync(l => l.Id == id);
    }

    public async Task<IReadOnlyList<Lead>> GetLeadsByStatusAsync(LeadStatus status)
    {
        return await _context.Leads
            .Include(l => l.Business)
            .Where(l => l.Status == status)
            .ToListAsync();
    }

    private IQueryable<Lead> ApplyFilters(LeadStatus? status, Guid? assignedUserId, string? tag, string? companySlug = null)
    {
        var query = _context.Leads
            .Include(l => l.Business)
                .ThenInclude(b => b.LeadScore)
            .Include(l => l.Business)
                .ThenInclude(b => b.WebsiteAnalysis)
            .Include(l => l.AssignedUser)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(l => l.Status == status.Value);
        }

        if (assignedUserId.HasValue)
        {
            query = query.Where(l => l.AssignedUserId == assignedUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            query = query.Where(l => l.Tags != null && l.Tags.ToLower().Contains(tag.ToLower()));
        }

        if (!string.IsNullOrWhiteSpace(companySlug))
        {
            query = query.Where(l => l.CompanySlug == companySlug);
        }

        return query;
    }

    public async Task<IReadOnlyList<Lead>> GetPagedLeadsAsync(
        LeadStatus? status,
        Guid? assignedUserId,
        string? tag,
        int skip,
        int take,
        string? companySlug = null)
    {
        var query = ApplyFilters(status, assignedUserId, tag, companySlug);
        return await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
    }

    public async Task<int> GetLeadsCountAsync(LeadStatus? status, Guid? assignedUserId, string? tag, string? companySlug = null)
    {
        var query = ApplyFilters(status, assignedUserId, tag, companySlug);
        return await query.CountAsync();
    }

    public async Task<Dictionary<LeadStatus, int>> GetLeadCountByStatusAsync()
    {
        var counts = await _context.Leads
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        var result = Enum.GetValues<LeadStatus>()
            .ToDictionary(status => status, status => 0);

        foreach (var c in counts)
        {
            result[c.Status] = c.Count;
        }

        return result;
    }
}
