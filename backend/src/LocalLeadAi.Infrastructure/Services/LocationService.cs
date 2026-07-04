using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using LocalLeadAi.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace LocalLeadAi.Infrastructure.Services;

public class LocationService : ILocationService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<LocationService> _logger;

    public LocationService(HttpClient httpClient, ILogger<LocationService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        
        _httpClient.Timeout = TimeSpan.FromSeconds(8);
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "LocalLeadAi/1.0 (contact@localleadai.com)");
    }

    public async Task<GeocodeResult?> ReverseGeocodeAsync(double latitude, double longitude)
    {
        var url = $"https://nominatim.openstreetmap.org/reverse?format=json&lat={latitude}&lon={longitude}&addressdetails=1";

        try
        {
            _logger.LogInformation("Calling Nominatim Reverse Geocoding for lat={Latitude}, lng={Longitude}", latitude, longitude);
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var jsonString = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(jsonString);
            var root = doc.RootElement;

            var result = new GeocodeResult
            {
                Latitude = latitude,
                Longitude = longitude
            };

            if (root.TryGetProperty("address", out var addressProp))
            {
                result.City = GetPropertyValue(addressProp, "city", "town", "village", "municipality", "suburb");
                result.District = GetPropertyValue(addressProp, "district", "county", "state_district");
                result.State = GetPropertyValue(addressProp, "state");
                result.Country = GetPropertyValue(addressProp, "country");
                result.PostalCode = GetPropertyValue(addressProp, "postcode");
            }

            // Fetch TimeZone
            result.TimeZone = await FetchTimeZoneAsync(latitude, longitude, result.Country);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error reverse geocoding lat={Latitude}, lng={Longitude}", latitude, longitude);
            return null;
        }
    }

    public async Task<IReadOnlyList<LocationSuggestion>> SearchLocationAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<LocationSuggestion>();
        }

        var url = $"https://nominatim.openstreetmap.org/search?q={Uri.EscapeDataString(query)}&format=json&addressdetails=1&limit=5";
        var suggestions = new List<LocationSuggestion>();

        try
        {
            _logger.LogInformation("Calling Nominatim Search for query='{Query}'", query);
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var jsonString = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(jsonString);
            
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return suggestions;
            }

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                try
                {
                    var displayName = item.GetProperty("display_name").GetString() ?? "";
                    
                    double lat = double.Parse(item.GetProperty("lat").GetString() ?? "0");
                    double lon = double.Parse(item.GetProperty("lon").GetString() ?? "0");

                    var suggestion = new LocationSuggestion
                    {
                        DisplayName = displayName,
                        Latitude = lat,
                        Longitude = lon
                    };

                    if (item.TryGetProperty("address", out var addressProp))
                    {
                        suggestion.City = GetPropertyValue(addressProp, "city", "town", "village", "municipality");
                        suggestion.State = GetPropertyValue(addressProp, "state");
                        suggestion.Country = GetPropertyValue(addressProp, "country");
                        suggestion.PostalCode = GetPropertyValue(addressProp, "postcode");
                    }

                    suggestions.Add(suggestion);
                }
                catch
                {
                    // Skip malformed suggestion
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching location search query='{Query}'", query);
        }

        return suggestions;
    }

    private async Task<string?> FetchTimeZoneAsync(double lat, double lng, string? country)
    {
        try
        {
            var tzUrl = $"https://timeapi.io/api/Time/current/coordinate?latitude={lat}&longitude={lng}";
            var tzResponse = await _httpClient.GetAsync(tzUrl);
            if (tzResponse.IsSuccessStatusCode)
            {
                var json = await tzResponse.Content.ReadAsStringAsync();
                using var tzDoc = JsonDocument.Parse(json);
                if (tzDoc.RootElement.TryGetProperty("timeZone", out var tzProp))
                {
                    return tzProp.GetString();
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not fetch timezone from timeapi.io");
        }

        // Graceful country fallback mappings
        if (!string.IsNullOrEmpty(country))
        {
            var countryLower = country.ToLower();
            if (countryLower.Contains("india")) return "Asia/Kolkata";
            if (countryLower.Contains("united states") || countryLower.Contains("usa")) return "America/New_York";
            if (countryLower.Contains("united kingdom") || countryLower.Contains("uk")) return "Europe/London";
            if (countryLower.Contains("germany")) return "Europe/Berlin";
            if (countryLower.Contains("france")) return "Europe/Paris";
            if (countryLower.Contains("australia")) return "Australia/Sydney";
            if (countryLower.Contains("canada")) return "America/Toronto";
        }

        return null;
    }

    private string? GetPropertyValue(JsonElement element, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (element.TryGetProperty(key, out var val))
            {
                return val.GetString();
            }
        }
        return null;
    }
}
