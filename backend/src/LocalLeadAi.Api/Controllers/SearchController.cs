using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using LocalLeadAi.Api.Services;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using System.Linq;

using Microsoft.Extensions.Configuration;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public partial class SearchController : ControllerBase
{
    private readonly INearbySearchService _nearbySearchService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IConfiguration _configuration;

    public SearchController(INearbySearchService nearbySearchService, IUnitOfWork unitOfWork, IConfiguration configuration)
    {
        _nearbySearchService = nearbySearchService;
        _unitOfWork = unitOfWork;
        _configuration = configuration;
    }

    private struct SearchCell
    {
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double Radius { get; set; }
    }

    private List<SearchCell> GenerateSearchCells(double lat, double lng, double radiusKm)
    {
        var cells = new List<SearchCell>();
        
        // 1. Center cell
        cells.Add(new SearchCell { Latitude = lat, Longitude = lng, Radius = radiusKm });

        if (radiusKm <= 5.0)
        {
            return cells; // Only 1 search for small radius
        }

        // Hexagonal ring coordinates (6 outer points)
        // Offset distance from center is 0.55 * radiusKm
        double dist = radiusKm * 0.55;
        double cellRadius = radiusKm * 0.60; // Overlapping radius to prevent gaps

        for (int i = 0; i < 6; i++)
        {
            double angle = i * 60.0 * Math.PI / 180.0;
            
            double dx = dist * Math.Cos(angle);
            double dy = dist * Math.Sin(angle);

            double deltaLat = dy / 111.0;
            double deltaLng = dx / (111.0 * Math.Cos(lat * Math.PI / 180.0));

            cells.Add(new SearchCell
            {
                Latitude = lat + deltaLat,
                Longitude = lng + deltaLng,
                Radius = cellRadius
            });
        }

        return cells;
    }

    [HttpGet("nearby")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<Business>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchNearby(
        [FromQuery] string category, 
        [FromQuery] double latitude, 
        [FromQuery] double longitude, 
        [FromQuery] double radius = 20.0,
        [FromQuery] bool refresh = false)
    {
        if (!GetCurrentUserId().HasValue) return Unauthorized();
        if (string.IsNullOrWhiteSpace(category) || category.Length > 100)
        {
            return BadRequest("Category is required.");
        }

        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180)
        {
            return BadRequest("Invalid latitude or longitude coordinates.");
        }

        if (!double.IsFinite(radius) || radius < 0.1 || radius > 100)
        {
            return BadRequest("Radius must be between 0.1 and 100 KM.");
        }

        // 1. API Cache Lookup
        var cacheKey = $"nearby_search:{category.ToLower().Trim()}:{Math.Round(latitude, 4)}:{Math.Round(longitude, 4)}:{radius}";
        var cached = await _unitOfWork.ApiCaches.GetAsync(c => c.CacheKey == cacheKey);
        var cacheEntry = cached.FirstOrDefault();

        if (!refresh && cacheEntry != null && cacheEntry.ExpiresAt > DateTime.UtcNow)
        {
            var serializeOptions = new JsonSerializerOptions
            {
                ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
            };
            var cachedBusinesses = JsonSerializer.Deserialize<List<Business>>(cacheEntry.ResponseJson, serializeOptions);
            if (cachedBusinesses != null)
            {
                var cachedIds = cachedBusinesses.Select(b => b.Id).ToArray();
                var currentBusinesses = await _unitOfWork.Businesses.GetAsync(b => cachedIds.Contains(b.Id));
                foreach (var current in currentBusinesses)
                    if (BusinessQuality.PermanentlyClosed(current.BusinessStatus))
                        cachedBusinesses.RemoveAll(b => b.Id == current.Id);
                foreach (var b in cachedBusinesses)
                {
                    var dist = CalculateHaversineDistance(latitude, longitude, b.Latitude, b.Longitude);
                    b.Distance = Math.Round(dist, 2);
                }

                // Filter by radius & sort: 1. Distance, 2. Relevance, 3. Rating
                var sortedCached = cachedBusinesses
                    .Where(b => b.Distance <= radius)
                    .OrderBy(b => b.Distance)
                    .ThenByDescending(b => GetRelevanceScore(b, category))
                    .ThenByDescending(b => b.Rating)
                    .ToList();

                // Populate fallback values for missing phone or address
                foreach (var b in sortedCached)
                {
                    // Missing phone remains unknown; display fallbacks belong in the UI.
                    if (string.IsNullOrWhiteSpace(b.Address) || b.Address == "Address not listed") b.Address = "Address not available from provider";
                }

                // Log search history for user
                var currentUserId = GetCurrentUserId();
                if (currentUserId.HasValue)
                {
                    var history = new SearchHistory
                    {
                        Category = category,
                        Latitude = latitude,
                        Longitude = longitude,
                        Radius = radius,
                        ResultsCount = sortedCached.Count,
                        UserId = currentUserId.Value
                    };
                    await _unitOfWork.SearchHistories.AddAsync(history);
                    await _unitOfWork.CompleteAsync();
                }

                Response.Headers["X-Discovery-Cache"] = "true";
                Response.Headers["X-Discovery-Observed-At"] = (cacheEntry.UpdatedAt ?? cacheEntry.CreatedAt).ToString("O");
                return Ok(sortedCached.Where(b => !BusinessQuality.PermanentlyClosed(b.BusinessStatus)).ToList());
            }
        }

        // 2. Fetch businesses from provider (cache miss or expired)
        // Divide search area into overlapping cells for Google Places to bypass the 60 results limit. For Overpass, 1 query is enough.
        var isGoogle = !string.IsNullOrEmpty(_configuration["Google:ApiKey"]);
        var cells = isGoogle
            ? GenerateSearchCells(latitude, longitude, radius)
            : new List<SearchCell> { new SearchCell { Latitude = latitude, Longitude = longitude, Radius = radius } };
        var allDiscovered = new List<Business>();
        var successfulCells = 0;

        foreach (var cell in cells)
        {
            try
            {
                var cellDiscovered = await _nearbySearchService.SearchNearbyAsync(category, cell.Latitude, cell.Longitude, cell.Radius);
                allDiscovered.AddRange(cellDiscovered);
                successfulCells++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Search failed for cell at [{cell.Latitude:F4}, {cell.Longitude:F4}]: {ex.Message}");
            }
        }

        if (successfulCells == 0)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Business search providers are currently unavailable. Please try again later." });
        
        // Deduplicate the consolidated list retrieved from all search cells
        var uniqueDiscovered = Deduplicate(allDiscovered);
        var results = new List<Business>();

        // Import or resolve in local database
        foreach (var business in uniqueDiscovered)
        {
            if (string.IsNullOrEmpty(business.GooglePlaceId)) continue;

            var distance = CalculateHaversineDistance(latitude, longitude, business.Latitude, business.Longitude);

            Business? existing = null;
            if (!string.IsNullOrEmpty(business.GooglePlaceId))
            {
                existing = await _unitOfWork.Businesses.GetByPlaceIdAsync(business.GooglePlaceId);
            }
            if (existing == null)
            {
                // Strict deduplication check: check if a business with the same name exists at very similar coordinates
                var normalizedName = business.Name.Trim().ToLower();
                var potentialMatches = await _unitOfWork.Businesses.GetAsync(b => 
                    b.Name.ToLower() == normalizedName && 
                    Math.Abs(b.Latitude - business.Latitude) < 0.0005 && 
                    Math.Abs(b.Longitude - business.Longitude) < 0.0005);
                existing = potentialMatches.FirstOrDefault();
            }

            if (existing != null)
            {
                existing.Distance = Math.Round(distance, 2);
                
                // Update and merge properties
                MergeBusinesses(existing, business);

                if (distance <= radius)
                {
                    results.Add(existing);
                }
            }
            else
            {
                business.Distance = Math.Round(distance, 2);
                // Add to database
                await _unitOfWork.Businesses.AddAsync(business);

                if (distance <= radius)
                {
                    results.Add(business);
                }
            }
        }

        await _unitOfWork.CompleteAsync();

        // Sort results: 1. Distance, 2. Relevance, 3. Rating
        var sortedResults = results
            .OrderBy(b => b.Distance)
            .ThenByDescending(b => GetRelevanceScore(b, category))
            .ThenByDescending(b => b.Rating)
            .ToList();

        // Populate fallback values for missing phone or address
        foreach (var b in sortedResults)
        {
            // Missing phone remains unknown; display fallbacks belong in the UI.
            if (string.IsNullOrWhiteSpace(b.Address) || b.Address == "Address not listed") b.Address = "Address not available from provider";
        }

        // Log search history for user first to avoid cache rollback failures
        var userId = GetCurrentUserId();
        if (userId.HasValue)
        {
            try
            {
                var history = new SearchHistory
                {
                    Category = category,
                    Latitude = latitude,
                    Longitude = longitude,
                    Radius = radius,
                    ResultsCount = sortedResults.Count,
                    CompanySlug = CompanyContext.ResolveCompany(User, Request),
                    UserId = userId.Value
                };
                await _unitOfWork.SearchHistories.AddAsync(history);
                await _unitOfWork.CompleteAsync();
            }
            catch
            {
                // Proceed if history log fails
            }
        }

        // Save search results to API Cache (with try-catch to prevent concurrent unique index violation crashes)
        try
        {
            var newCacheEntry = cacheEntry ?? new ApiCache { CacheKey = cacheKey };
            var options = new JsonSerializerOptions
            {
                ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
            };
            newCacheEntry.ResponseJson = JsonSerializer.Serialize(results, options);
            newCacheEntry.ExpiresAt = DateTime.UtcNow.AddDays(7); // Cache for 7 days
            newCacheEntry.UpdatedAt = DateTime.UtcNow;

            if (cacheEntry == null)
            {
                await _unitOfWork.ApiCaches.AddAsync(newCacheEntry);
            }
            await _unitOfWork.CompleteAsync();
        }
        catch
        {
            // Ignore cache write failures to ensure service availability
        }

        Response.Headers["X-Discovery-Cache"] = "false";
        Response.Headers["X-Discovery-Observed-At"] = DateTime.UtcNow.ToString("O");
        return Ok(sortedResults.Where(b => !BusinessQuality.PermanentlyClosed(b.BusinessStatus)).ToList());
    }

    private List<Business> Deduplicate(IEnumerable<Business> businesses)
    {
        var unique = new List<Business>();
        foreach (var b in businesses)
        {
            bool isDuplicate = false;
            foreach (var u in unique)
            {
                // 1. Same Place ID
                if (!string.IsNullOrEmpty(b.GooglePlaceId) && !string.IsNullOrEmpty(u.GooglePlaceId) && b.GooglePlaceId == u.GooglePlaceId)
                {
                    isDuplicate = true;
                    MergeBusinesses(u, b);
                    break;
                }

                var nameB = NormalizeString(b.Name);
                var nameU = NormalizeString(u.Name);
                var addrB = NormalizeString(b.Address);
                var addrU = NormalizeString(u.Address);

                // 2. Same Name and Address
                if (!string.IsNullOrEmpty(nameB) && nameB == nameU && !string.IsNullOrEmpty(addrB) && addrB == addrU)
                {
                    isDuplicate = true;
                    MergeBusinesses(u, b);
                    break;
                }

                // 3. Same Name and very close Coordinates (within 50m)
                if (!string.IsNullOrEmpty(nameB) && nameB == nameU)
                {
                    var dist = CalculateHaversineDistance(b.Latitude, b.Longitude, u.Latitude, u.Longitude);
                    if (dist < 0.05)
                    {
                        isDuplicate = true;
                        MergeBusinesses(u, b);
                        break;
                    }
                }

                // Nearby shops can share a building, address or coordinates.
                // Proximity alone is not evidence of duplicate identity.
            }

            if (!isDuplicate)
            {
                unique.Add(b);
            }
        }
        return unique;
    }

    private string NormalizeString(string? val)
    {
        if (string.IsNullOrEmpty(val)) return string.Empty;
        return new string(val.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c)).ToArray());
    }

    private void MergeBusinesses(Business target, Business source)
    {
        if (string.IsNullOrEmpty(target.Phone) && !string.IsNullOrEmpty(source.Phone)) target.Phone = source.Phone;
        if (string.IsNullOrEmpty(target.Website) && !string.IsNullOrEmpty(source.Website)) target.Website = source.Website;
        if (string.IsNullOrEmpty(target.Email) && !string.IsNullOrEmpty(source.Email)) target.Email = source.Email;
        if (string.IsNullOrEmpty(target.OpeningHours) && !string.IsNullOrEmpty(source.OpeningHours)) target.OpeningHours = source.OpeningHours;
        if (string.IsNullOrEmpty(target.PrimaryPhotoUrl) && !string.IsNullOrEmpty(source.PrimaryPhotoUrl)) target.PrimaryPhotoUrl = source.PrimaryPhotoUrl;
        if (BusinessQuality.PermanentlyClosed(source.BusinessStatus) || string.IsNullOrEmpty(target.BusinessStatus)) target.BusinessStatus = source.BusinessStatus;
        if (string.IsNullOrEmpty(target.Street) && !string.IsNullOrEmpty(source.Street)) target.Street = source.Street;
        if (string.IsNullOrEmpty(target.Area) && !string.IsNullOrEmpty(source.Area)) target.Area = source.Area;
        if (string.IsNullOrEmpty(target.City) && !string.IsNullOrEmpty(source.City)) target.City = source.City;
        if (string.IsNullOrEmpty(target.District) && !string.IsNullOrEmpty(source.District)) target.District = source.District;
        if (string.IsNullOrEmpty(target.State) && !string.IsNullOrEmpty(source.State)) target.State = source.State;
        if (string.IsNullOrEmpty(target.Country) && !string.IsNullOrEmpty(source.Country)) target.Country = source.Country;
        if (string.IsNullOrEmpty(target.PostalCode) && !string.IsNullOrEmpty(source.PostalCode)) target.PostalCode = source.PostalCode;
        if (string.IsNullOrEmpty(target.Subcategory) && !string.IsNullOrEmpty(source.Subcategory)) target.Subcategory = source.Subcategory;
        if (string.IsNullOrEmpty(target.PriceLevel) && !string.IsNullOrEmpty(source.PriceLevel)) target.PriceLevel = source.PriceLevel;
        if (string.IsNullOrEmpty(target.Description) && !string.IsNullOrEmpty(source.Description)) target.Description = source.Description;
        if (string.IsNullOrEmpty(target.AccessibilityInfo) && !string.IsNullOrEmpty(source.AccessibilityInfo)) target.AccessibilityInfo = source.AccessibilityInfo;
        if (target.Rating == 0.0 && source.Rating > 0.0)
        {
            target.Rating = source.Rating;
            target.ReviewCount = source.ReviewCount;
        }
    }

    private int GetRelevanceScore(Business b, string category)
    {
        if (string.IsNullOrEmpty(category)) return 0;
        var cat = category.ToLower().Trim();
        int score = 0;
        
        var name = b.Name?.ToLower() ?? "";
        var mainCat = b.Category?.ToLower() ?? "";
        var subCat = b.Subcategory?.ToLower() ?? "";
        var desc = b.Description?.ToLower() ?? "";

        if (name.Contains(cat)) score += 10;
        if (mainCat.Contains(cat)) score += 5;
        if (subCat.Contains(cat)) score += 3;
        if (desc.Contains(cat)) score += 1;

        return score;
    }

    private Guid? GetCurrentUserId()
    {
        var claimVal = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
            ?? User.FindFirst("sub")?.Value;
        
        if (Guid.TryParse(claimVal, out var parsedGuid))
        {
            return parsedGuid;
        }
        return null;
    }

    private double CalculateHaversineDistance(double lat1, double lon1, double lat2, double lon2)
    {
        var R = 6371; // Earth's radius in KM
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = 
            Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
            Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) * 
            Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private double ToRadians(double angle)
    {
        return Math.PI * angle / 180.0;
    }
}
