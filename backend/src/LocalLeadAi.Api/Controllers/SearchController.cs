using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Domain.Interfaces;
using System.Linq;

namespace LocalLeadAi.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class SearchController : ControllerBase
{
    private readonly INearbySearchService _nearbySearchService;
    private readonly IUnitOfWork _unitOfWork;

    public SearchController(INearbySearchService nearbySearchService, IUnitOfWork unitOfWork)
    {
        _nearbySearchService = nearbySearchService;
        _unitOfWork = unitOfWork;
    }

    [HttpGet("nearby")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<Business>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchNearby(
        [FromQuery] string category, 
        [FromQuery] double latitude, 
        [FromQuery] double longitude, 
        [FromQuery] double radius = 5.0)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return BadRequest("Category is required.");
        }

        if (latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180)
        {
            return BadRequest("Invalid latitude or longitude coordinates.");
        }

        if (radius <= 0 || radius > 50)
        {
            return BadRequest("Radius must be between 0.1 and 50 KM.");
        }

        // Fetch businesses from provider
        var discovered = await _nearbySearchService.SearchNearbyAsync(category, latitude, longitude, radius);
        
        var results = new List<Business>();

        // Import or resolve in local database
        foreach (var business in discovered)
        {
            if (string.IsNullOrEmpty(business.GooglePlaceId)) continue;

            var distance = CalculateHaversineDistance(latitude, longitude, business.Latitude, business.Longitude);

            var existing = await _unitOfWork.Businesses.GetByPlaceIdAsync(business.GooglePlaceId);
            if (existing != null)
            {
                existing.Distance = Math.Round(distance, 2);
                
                // Update status and details if newer details exist
                if (business.BusinessStatus != null)
                {
                    existing.BusinessStatus = business.BusinessStatus;
                }
                if (business.OpeningHours != null)
                {
                    existing.OpeningHours = business.OpeningHours;
                }
                if (business.PrimaryPhotoUrl != null)
                {
                    existing.PrimaryPhotoUrl = business.PrimaryPhotoUrl;
                }

                results.Add(existing);
            }
            else
            {
                business.Distance = Math.Round(distance, 2);
                // Add to database
                await _unitOfWork.Businesses.AddAsync(business);
                results.Add(business);
            }
        }

        await _unitOfWork.CompleteAsync();

        var sortedResults = results.OrderBy(b => b.Distance).ToList();

        // Log search history for user
        var userId = GetCurrentUserId();
        if (userId.HasValue)
        {
            var history = new SearchHistory
            {
                Category = category,
                Latitude = latitude,
                Longitude = longitude,
                Radius = radius,
                ResultsCount = sortedResults.Count,
                UserId = userId.Value
            };
            await _unitOfWork.SearchHistories.AddAsync(history);
            await _unitOfWork.CompleteAsync();
        }

        return Ok(sortedResults);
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
