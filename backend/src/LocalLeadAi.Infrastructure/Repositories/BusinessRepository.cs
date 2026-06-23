using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;

namespace LocalLeadAi.Infrastructure.Repositories;

public class BusinessRepository : Repository<Business>, IBusinessRepository
{
    public BusinessRepository(AppDbContext context) : base(context)
    {
    }

    public async Task<Business?> GetByPlaceIdAsync(string placeId)
    {
        return await _context.Businesses
            .FirstOrDefaultAsync(b => b.GooglePlaceId == placeId);
    }

    public async Task<Business?> GetWithDetailsAsync(Guid id)
    {
        return await _context.Businesses
            .Include(b => b.WebsiteAnalysis)
            .Include(b => b.LeadScore)
            .FirstOrDefaultAsync(b => b.Id == id);
    }

    private IQueryable<Business> ApplyFilters(
        string? category, 
        double? minRating, 
        bool? hasWebsite, 
        bool? hasEmail,
        bool? hasPhone,
        double? minLeadScore)
    {
        var query = _context.Businesses
            .Include(b => b.WebsiteAnalysis)
            .Include(b => b.LeadScore)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(b => b.Category != null && b.Category.ToLower().Contains(category.ToLower()));
        }

        if (minRating.HasValue)
        {
            query = query.Where(b => b.Rating >= minRating.Value);
        }

        if (hasWebsite.HasValue)
        {
            if (hasWebsite.Value)
                query = query.Where(b => b.Website != null && b.Website != "");
            else
                query = query.Where(b => b.Website == null || b.Website == "");
        }

        if (hasEmail.HasValue)
        {
            if (hasEmail.Value)
            {
                query = query.Where(b => (b.Email != null && b.Email != "") || (b.WebsiteAnalysis != null && b.WebsiteAnalysis.DetectedEmail != null && b.WebsiteAnalysis.DetectedEmail != ""));
            }
            else
            {
                query = query.Where(b => (b.Email == null || b.Email == "") && (b.WebsiteAnalysis == null || b.WebsiteAnalysis.DetectedEmail == null || b.WebsiteAnalysis.DetectedEmail == ""));
            }
        }

        if (hasPhone.HasValue)
        {
            if (hasPhone.Value)
                query = query.Where(b => b.Phone != null && b.Phone != "");
            else
                query = query.Where(b => b.Phone == null || b.Phone == "");
        }

        if (minLeadScore.HasValue)
        {
            query = query.Where(b => b.LeadScore != null && b.LeadScore.FinalScore >= minLeadScore.Value);
        }

        return query;
    }

    public async Task<IReadOnlyList<Business>> GetPagedAndFilteredAsync(
        string? category, 
        double? minRating, 
        bool? hasWebsite, 
        bool? hasEmail,
        bool? hasPhone,
        double? minLeadScore,
        int skip, 
        int take)
    {
        var query = ApplyFilters(category, minRating, hasWebsite, hasEmail, hasPhone, minLeadScore);
        
        return await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
    }

    public async Task<int> GetCountAsync(
        string? category, 
        double? minRating, 
        bool? hasWebsite, 
        bool? hasEmail,
        bool? hasPhone,
        double? minLeadScore)
    {
        var query = ApplyFilters(category, minRating, hasWebsite, hasEmail, hasPhone, minLeadScore);
        return await query.CountAsync();
    }
}
