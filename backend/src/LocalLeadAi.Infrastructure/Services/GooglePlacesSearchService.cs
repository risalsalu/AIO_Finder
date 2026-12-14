using System;
using System.Collections.Generic;
using System.Linq;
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

        var basicBusinesses = new List<Business>();

        try
        {
            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var jsonString = await response.Content.ReadAsStringAsync();
            basicBusinesses.AddRange(ParseGooglePlacesResponse(jsonString));

            string? nextPageToken = null;
            using (var doc = JsonDocument.Parse(jsonString))
            {
                if (doc.RootElement.TryGetProperty("next_page_token", out var tokenProp))
                {
                    nextPageToken = tokenProp.GetString();
                }
            }

            int retries = 3;
            while (!string.IsNullOrEmpty(nextPageToken) && retries > 0)
            {
                // Google requires a short delay before the next_page_token becomes valid
                await Task.Delay(2000);

                var nextUrl = $"https://maps.googleapis.com/maps/api/place/nearbysearch/json?pagetoken={nextPageToken}&key={_apiKey}";
                var nextResponse = await _httpClient.GetAsync(nextUrl);

                if (nextResponse.IsSuccessStatusCode)
                {
                    var nextJsonString = await nextResponse.Content.ReadAsStringAsync();
                    using var nextDoc = JsonDocument.Parse(nextJsonString);

                    if (nextDoc.RootElement.TryGetProperty("status", out var statusProp) && statusProp.GetString() == "INVALID_REQUEST")
                    {
                        retries--;
                        await Task.Delay(1000);
                        continue;
                    }

                    var nextBusinesses = ParseGooglePlacesResponse(nextJsonString);
                    basicBusinesses.AddRange(nextBusinesses);

                    if (nextDoc.RootElement.TryGetProperty("next_page_token", out var nextTokenProp))
                    {
                        nextPageToken = nextTokenProp.GetString();
                        retries = 3; // Reset retries for the new token
                    }
                    else
                    {
                        nextPageToken = null;
                    }
                }
                else
                {
                    break;
                }
            }

            // Perform follow-up details requests to merge responses
            var enrichedList = new List<Business>();
            foreach (var biz in basicBusinesses)
            {
                var enriched = await EnrichBusinessWithDetailsAsync(biz);
                if (!BusinessQuality.PermanentlyClosed(enriched.BusinessStatus)) enrichedList.Add(enriched);
            }
            return enrichedList;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Google Places API Exception: {ex.Message}");
            throw;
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

        if (doc.RootElement.TryGetProperty("status", out var providerStatus) &&
            providerStatus.GetString() is not ("OK" or "ZERO_RESULTS"))
            throw new HttpRequestException($"Google Places returned {providerStatus.GetString()}.");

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
                    Phone = null,
                    Website = null,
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

    private async Task<Business> EnrichBusinessWithDetailsAsync(Business business)
    {
        if (string.IsNullOrEmpty(_apiKey) || string.IsNullOrEmpty(business.GooglePlaceId) || business.GooglePlaceId.StartsWith("osm-"))
        {
            return business;
        }

        var url = $"https://maps.googleapis.com/maps/api/place/details/json?place_id={business.GooglePlaceId}&fields=business_status,international_phone_number,formatted_phone_number,website,url,price_level,editorial_summary,address_components,wheelchair_accessible_entrance,formatted_address,opening_hours&key={_apiKey}";

        try
        {
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode) return business;

            var jsonString = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(jsonString);
            
            if (!doc.RootElement.TryGetProperty("result", out var resultProp))
            {
                return business;
            }

            if (resultProp.TryGetProperty("formatted_address", out var formattedAddrProp))
            {
                business.Address = formattedAddrProp.GetString();
            }
            if (resultProp.TryGetProperty("business_status", out var businessStatus)) business.BusinessStatus = businessStatus.GetString();

            if (resultProp.TryGetProperty("formatted_phone_number", out var phoneProp))
            {
                business.Phone = phoneProp.GetString();
            }

            if (resultProp.TryGetProperty("website", out var webProp))
            {
                business.Website = webProp.GetString();
            }

            if (resultProp.TryGetProperty("url", out var urlProp))
            {
                business.GoogleMapsUrl = urlProp.GetString();
            }

            if (resultProp.TryGetProperty("price_level", out var priceProp) && priceProp.ValueKind == JsonValueKind.Number)
            {
                var priceVal = priceProp.GetInt32();
                business.PriceLevel = new string('$', Math.Max(1, Math.Min(4, priceVal)));
            }

            if (resultProp.TryGetProperty("editorial_summary", out var summaryProp) && summaryProp.TryGetProperty("overview", out var overviewProp))
            {
                business.Description = overviewProp.GetString();
            }

            if (resultProp.TryGetProperty("wheelchair_accessible_entrance", out var accessProp) && accessProp.ValueKind == JsonValueKind.True)
            {
                business.AccessibilityInfo = "Wheelchair accessible entrance available";
            }

            if (resultProp.TryGetProperty("opening_hours", out var openingHoursProp))
            {
                if (openingHoursProp.TryGetProperty("weekday_text", out var weekdayTextProp) && weekdayTextProp.ValueKind == JsonValueKind.Array)
                {
                    var hoursList = new List<string>();
                    foreach (var dayElement in weekdayTextProp.EnumerateArray())
                    {
                        var dayStr = dayElement.GetString();
                        if (dayStr != null) hoursList.Add(dayStr);
                    }
                    if (hoursList.Count > 0)
                    {
                        business.OpeningHours = string.Join("; ", hoursList);
                    }
                }
                else if (openingHoursProp.TryGetProperty("open_now", out var openNowProp) && (openNowProp.ValueKind == JsonValueKind.True || openNowProp.ValueKind == JsonValueKind.False))
                {
                    business.OpeningHours = openNowProp.GetBoolean() ? "Open Now" : "Closed";
                }
            }

            if (resultProp.TryGetProperty("address_components", out var addressCompProp) && addressCompProp.ValueKind == JsonValueKind.Array)
            {
                PopulateAddressComponents(addressCompProp, business);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Google Places Details Exception for {business.GooglePlaceId}: {ex.Message}");
        }

        return business;
    }

    private void PopulateAddressComponents(JsonElement addressComponents, Business business)
    {
        string? streetNumber = null;
        string? route = null;
        string? sublocality = null;
        
        foreach (var comp in addressComponents.EnumerateArray())
        {
            if (!comp.TryGetProperty("types", out var typesProp) || typesProp.ValueKind != JsonValueKind.Array) continue;
            
            var types = new List<string>();
            foreach (var typeElement in typesProp.EnumerateArray())
            {
                var typeStr = typeElement.GetString();
                if (typeStr != null) types.Add(typeStr);
            }
            
            var longName = comp.TryGetProperty("long_name", out var nameProp) ? nameProp.GetString() : null;
            if (longName == null) continue;

            if (types.Contains("street_number")) streetNumber = longName;
            else if (types.Contains("route")) route = longName;
            else if (types.Contains("sublocality") || types.Contains("sublocality_level_1") || types.Contains("neighborhood")) sublocality = longName;
            else if (types.Contains("locality")) business.City = longName;
            else if (types.Contains("administrative_area_level_2")) business.District = longName;
            else if (types.Contains("administrative_area_level_1")) business.State = longName;
            else if (types.Contains("country")) business.Country = longName;
            else if (types.Contains("postal_code")) business.PostalCode = longName;
        }

        if (route != null)
        {
            business.Street = string.IsNullOrEmpty(streetNumber) ? route : $"{streetNumber} {route}";
        }
        business.Area = sublocality;
    }
}
