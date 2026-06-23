using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Infrastructure.Services;

public class NearbySearchDispatcher : INearbySearchService
{
    private readonly OverpassSearchService _overpassService;
    private readonly GooglePlacesSearchService _googlePlacesService;
    private readonly IConfiguration _configuration;

    public NearbySearchDispatcher(
        OverpassSearchService overpassService,
        GooglePlacesSearchService googlePlacesService,
        IConfiguration configuration)
    {
        _overpassService = overpassService;
        _googlePlacesService = googlePlacesService;
        _configuration = configuration;
    }

    public async Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm)
    {
        var apiKey = _configuration["Google:ApiKey"];

        if (!string.IsNullOrEmpty(apiKey))
        {
            try
            {
                Console.WriteLine("Executing Nearby Search using Google Places API");
                return await _googlePlacesService.SearchNearbyAsync(category, latitude, longitude, radiusInKm);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Google Places Search failed, falling back to Overpass API: {ex.Message}");
            }
        }

        Console.WriteLine("Executing Nearby Search using OpenStreetMap Overpass API");
        return await _overpassService.SearchNearbyAsync(category, latitude, longitude, radiusInKm);
    }
}
