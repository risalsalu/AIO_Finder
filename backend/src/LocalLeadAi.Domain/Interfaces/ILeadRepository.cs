using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Enums;

namespace LocalLeadAi.Domain.Interfaces;

public interface ILeadRepository : IRepository<Lead>
{
    Task<Lead?> GetWithDetailsAsync(Guid id);
    Task<IReadOnlyList<Lead>> GetLeadsByStatusAsync(LeadStatus status);
    Task<IReadOnlyList<Lead>> GetPagedLeadsAsync(
        LeadStatus? status,
        Guid? assignedUserId,
        string? tag,
        int skip,
        int take);
    Task<int> GetLeadsCountAsync(LeadStatus? status, Guid? assignedUserId, string? tag);
    Task<Dictionary<LeadStatus, int>> GetLeadCountByStatusAsync();
}
