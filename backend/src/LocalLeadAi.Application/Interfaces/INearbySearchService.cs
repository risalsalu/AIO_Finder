using System.Collections.Generic;
using System.Threading.Tasks;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Application.Interfaces;

public interface INearbySearchService
{
    Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm);
}
