using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Infrastructure.Services;

public class GooglePlacesSearchService : INearbySearchService
{
    private readonly HttpClient _httpClient;
    private readonly string? _apiKey;

    public GooglePlacesSearchService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiKey = configuration["Google:ApiKey"];
    }

    public async Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm)
    {
        if (string.IsNullOrEmpty(_apiKey))
        {
            throw new InvalidOperationException("Google Places API Key is not configured.");
        }

        var radiusInMeters = radiusInKm * 1000;
        var googleCategory = MapToGoogleCategory(category);
        
        var url = $"https://maps.googleapis.com/maps/api/place/nearbysearch/json?location={latitude},{longitude}&radius={radiusInMeters}&keyword={googleCategory}&key={_apiKey}";

        try
        {
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var jsonString = await response.Content.ReadAsStringAsync();
            return ParseGooglePlacesResponse(jsonString);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Google Places API Exception: {ex.Message}");
            return Array.Empty<Business>();
        }
    }

    private string MapToGoogleCategory(string category)
    {
        // Google uses lowercased keywords. Return input keyword directly or check simple cases
        return category.ToLower().Trim();
    }

    private List<Business> ParseGooglePlacesResponse(string jsonString)
    {
        var businesses = new List<Business>();
        using var doc = JsonDocument.Parse(jsonString);

        if (!doc.RootElement.TryGetProperty("results", out var resultsProp) || resultsProp.ValueKind != JsonValueKind.Array)
        {
            return businesses;
        }

        foreach (var result in resultsProp.EnumerateArray())
        {
            try
            {
                var name = result.GetProperty("name").GetString() ?? "Local Business";
                var placeId = result.GetProperty("place_id").GetString() ?? Guid.NewGuid().ToString();
                var address = result.TryGetProperty("vicinity", out var vicProp) ? vicProp.GetString() : "Address not listed";
                
                var geometry = result.GetProperty("geometry");
                var location = geometry.GetProperty("location");
                var lat = location.GetProperty("lat").GetDouble();
                var lon = location.GetProperty("lng").GetDouble();

                double rating = 0.0;
                if (result.TryGetProperty("rating", out var ratingProp) && ratingProp.ValueKind == JsonValueKind.Number)
                {
                    rating = ratingProp.GetDouble();
                }

                int reviewCount = 0;
                if (result.TryGetProperty("user_ratings_total", out var reviewCountProp) && reviewCountProp.ValueKind == JsonValueKind.Number)
                {
                    reviewCount = reviewCountProp.GetInt32();
                }

                // Note: Nearbysearch doesn't return website, phone, or email. 
                // We'll populate these from the details endpoint later or check if they are fetched on website enrich.
                // We'll build the Google Maps URL:
                var mapsUrl = $"https://www.google.com/maps/place/?q=place_id:{placeId}";

                string? category = null;
                if (result.TryGetProperty("types", out var typesProp) && typesProp.ValueKind == JsonValueKind.Array && typesProp.GetArrayLength() > 0)
                {
                    category = typesProp[0].GetString();
                }

                string? status = null;
                if (result.TryGetProperty("business_status", out var statusProp))
                {
                    status = statusProp.GetString();
                }

                string? openingHours = null;
                if (result.TryGetProperty("opening_hours", out var openingHoursProp))
                {
                    if (openingHoursProp.TryGetProperty("open_now", out var openNowProp) && (openNowProp.ValueKind == JsonValueKind.True || openNowProp.ValueKind == JsonValueKind.False))
                    {
                        openingHours = openNowProp.GetBoolean() ? "Open Now" : "Closed";
                    }
                }

                string? photoUrl = null;
                if (result.TryGetProperty("photos", out var photosProp) && photosProp.ValueKind == JsonValueKind.Array && photosProp.GetArrayLength() > 0)
                {
                    var firstPhoto = photosProp[0];
                    if (firstPhoto.TryGetProperty("photo_reference", out var photoRefProp))
                    {
                        var photoRef = photoRefProp.GetString();
                        if (!string.IsNullOrEmpty(photoRef))
                        {
                            photoUrl = $"https://maps.googleapis.com/maps/api/place/photo?maxwidth=400&photo_reference={photoRef}&key={_apiKey}";
                        }
                    }
                }

                businesses.Add(new Business
                {
                    GooglePlaceId = placeId,
                    Name = name,
                    Address = address,
                    Phone = null, // Needs places details query or web enrich
                    Website = null, // Needs places details query or web enrich
                    Email = null,
                    Rating = rating,
                    ReviewCount = reviewCount,
                    OpeningHours = openingHours,
                    Latitude = lat,
                    Longitude = lon,
                    GoogleMapsUrl = mapsUrl,
                    Category = category ?? "Business",
                    SocialLinks = null,
                    BusinessStatus = status,
                    PrimaryPhotoUrl = photoUrl
                });
            }
            catch
            {
                // Element parsing failed, skip
            }
        }

        return businesses;
    }
}
