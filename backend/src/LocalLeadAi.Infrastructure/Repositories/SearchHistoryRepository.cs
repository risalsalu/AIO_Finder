using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using LocalLeadAi.Infrastructure.Data;

namespace LocalLeadAi.Infrastructure.Repositories;

public class SearchHistoryRepository : Repository<SearchHistory>, ISearchHistoryRepository
{
    public SearchHistoryRepository(AppDbContext context) : base(context)
    {
    }

    public async Task<IReadOnlyList<SearchHistory>> GetByUserIdAsync(Guid userId)
    {
        return await _context.SearchHistories
            .Where(sh => sh.UserId == userId)
            .OrderByDescending(sh => sh.CreatedAt)
            .ToListAsync();
    }
}
