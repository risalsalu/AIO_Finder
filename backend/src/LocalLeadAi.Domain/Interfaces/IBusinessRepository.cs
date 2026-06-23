using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Domain.Interfaces;

public interface IBusinessRepository : IRepository<Business>
{
    Task<Business?> GetByPlaceIdAsync(string placeId);
    Task<Business?> GetWithDetailsAsync(Guid id);
    Task<IReadOnlyList<Business>> GetPagedAndFilteredAsync(
        string? category, 
        double? minRating, 
        bool? hasWebsite, 
        bool? hasEmail,
        bool? hasPhone,
        double? minLeadScore,
        int skip, 
        int take);
    Task<int> GetCountAsync(
        string? category, 
        double? minRating, 
        bool? hasWebsite, 
        bool? hasEmail,
        bool? hasPhone,
        double? minLeadScore);
}
