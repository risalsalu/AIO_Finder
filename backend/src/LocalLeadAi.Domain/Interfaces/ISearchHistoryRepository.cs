using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Domain.Interfaces;

public interface ISearchHistoryRepository : IRepository<SearchHistory>
{
    Task<IReadOnlyList<SearchHistory>> GetByUserIdAsync(Guid userId);
}
