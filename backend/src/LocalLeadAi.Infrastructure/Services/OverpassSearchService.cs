using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using LocalLeadAi.Application.Interfaces;
using LocalLeadAi.Domain.Entities;

namespace LocalLeadAi.Infrastructure.Services;

public class OverpassSearchService : INearbySearchService
{
    private readonly HttpClient _httpClient;

    public OverpassSearchService(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "LocalLeadAi/1.0 (contact@localleadai.com)");
    }

    public async Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm)
    {
        var radiusInMeters = radiusInKm * 1000;
        var osmQuery = BuildOverpassQuery(category, latitude, longitude, radiusInMeters);

        var content = new FormUrlEncodedContent(new[]
        {
            new KeyValuePair<string, string>("data", osmQuery)
        });

        try
        {
            var response = await _httpClient.PostAsync("https://overpass-api.de/api/interpreter", content);
            response.EnsureSuccessStatusCode();

            var jsonString = await response.Content.ReadAsStringAsync();
            return ParseOverpassResponse(jsonString, category);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Overpass Search Exception: {ex.Message}");
            return Array.Empty<Business>();
        }
    }

    private string BuildOverpassQuery(string category, double lat, double lon, double radius)
    {
        var queryFilters = GetOsmFilters(category);
        
        var nodeFilters = string.Join("\n", queryFilters.Select(f => $"  node{f}(around:{radius}, {lat}, {lon});"));
        var wayFilters = string.Join("\n", queryFilters.Select(f => $"  way{f}(around:{radius}, {lat}, {lon});"));

        return $@"[out:json][timeout:30];
(
{nodeFilters}
{wayFilters}
);
out center;
";
    }

    private List<string> GetOsmFilters(string category)
    {
        var cat = category.ToLower().Trim();
        var filters = new List<string>();

        switch (cat)
        {
            case "restaurant":
                filters.Add("[\"amenity\"=\"restaurant\"]");
                break;
            case "cafe":
                filters.Add("[\"amenity\"=\"cafe\"]");
                break;
            case "hotel":
                filters.Add("[\"tourism\"=\"hotel\"]");
                break;
            case "resort":
                filters.Add("[\"tourism\"=\"resort\"]");
                break;
            case "clinic":
                filters.Add("[\"amenity\"=\"clinic\"]");
                filters.Add("[\"amenity\"=\"doctors\"]");
                break;
            case "hospital":
                filters.Add("[\"amenity\"=\"hospital\"]");
                break;
            case "salon":
                filters.Add("[\"shop\"=\"hairdresser\"]");
                filters.Add("[\"shop\"=\"beauty\"]");
                break;
            case "gym":
                filters.Add("[\"leisure\"=\"fitness_centre\"]");
                filters.Add("[\"leisure\"=\"sports_centre\"]");
                break;
            case "school":
                filters.Add("[\"amenity\"=\"school\"]");
                filters.Add("[\"amenity\"=\"kindergarten\"]");
                break;
            case "bakery":
                filters.Add("[\"shop\"=\"bakery\"]");
                break;
            case "supermarket":
                filters.Add("[\"shop\"=\"supermarket\"]");
                break;
            case "electronics shop":
            case "electronics":
                filters.Add("[\"shop\"=\"electronics\"]");
                break;
            default:
                // Custom fallback search filters
                filters.Add($"[\"amenity\"=\"{cat}\"]");
                filters.Add($"[\"shop\"=\"{cat}\"]");
                filters.Add($"[\"tourism\"=\"{cat}\"]");
                break;
        }

        return filters;
    }

    private List<Business> ParseOverpassResponse(string jsonString, string defaultCategory)
    {
        var businesses = new List<Business>();
        using var doc = JsonDocument.Parse(jsonString);

        if (!doc.RootElement.TryGetProperty("elements", out var elementsProp) || elementsProp.ValueKind != JsonValueKind.Array)
        {
            return businesses;
        }

        foreach (var element in elementsProp.EnumerateArray())
        {
            try
            {
                if (!element.TryGetProperty("tags", out var tagsProp) || !tagsProp.TryGetProperty("name", out var nameProp))
                {
                    continue; // Skip elements without a name tag
                }

                var name = nameProp.GetString() ?? "Local Business";
                var type = element.GetProperty("type").GetString();
                var id = element.GetProperty("id").GetInt64();
                
                double lat = 0.0;
                double lon = 0.0;

                if (type == "node")
                {
                    lat = element.GetProperty("lat").GetDouble();
                    lon = element.GetProperty("lon").GetDouble();
                }
                else if ((type == "way" || type == "relation") && element.TryGetProperty("center", out var centerProp))
                {
                    lat = centerProp.GetProperty("lat").GetDouble();
                    lon = centerProp.GetProperty("lon").GetDouble();
                }
                else
                {
                    continue; // Can't fetch location
                }

                // Extract tags
                var phone = GetTagValue(tagsProp, "phone", "contact:phone", "mobile", "contact:mobile");
                var website = GetTagValue(tagsProp, "website", "contact:website", "url", "contact:url");
                var email = GetTagValue(tagsProp, "email", "contact:email");
                var openingHours = GetTagValue(tagsProp, "opening_hours");
                var category = GetTagValue(tagsProp, "amenity", "shop", "tourism") ?? defaultCategory;

                // Resolve Address
                var street = GetTagValue(tagsProp, "addr:street");
                var houseNumber = GetTagValue(tagsProp, "addr:housenumber");
                var city = GetTagValue(tagsProp, "addr:city");
                var postcode = GetTagValue(tagsProp, "addr:postcode");
                var district = GetTagValue(tagsProp, "addr:district", "addr:suburb");
                var state = GetTagValue(tagsProp, "addr:state");
                var country = GetTagValue(tagsProp, "addr:country");
                var subcategory = GetTagValue(tagsProp, "shop", "amenity", "tourism");

                string? address = null;
                if (!string.IsNullOrEmpty(street))
                {
                    address = $"{houseNumber} {street}".Trim();
                    if (!string.IsNullOrEmpty(city)) address += $", {city}";
                    if (!string.IsNullOrEmpty(postcode)) address += $" {postcode}";
                }
                else
                {
                    address = GetTagValue(tagsProp, "addr:full");
                }

                if (string.IsNullOrEmpty(address))
                {
                    var parts = new List<string>();
                    if (!string.IsNullOrEmpty(district)) parts.Add(district);
                    if (!string.IsNullOrEmpty(city)) parts.Add(city);
                    if (!string.IsNullOrEmpty(state)) parts.Add(state);
                    if (!string.IsNullOrEmpty(country)) parts.Add(country);
                    if (!string.IsNullOrEmpty(postcode)) parts.Add(postcode);
                    if (parts.Count > 0)
                    {
                        address = string.Join(", ", parts);
                    }
                }

                // Check tags for social URLs
                var facebook = GetTagValue(tagsProp, "facebook", "contact:facebook");
                var instagram = GetTagValue(tagsProp, "instagram", "contact:instagram");
                var twitter = GetTagValue(tagsProp, "twitter", "contact:twitter");

                var socials = new List<string>();
                if (!string.IsNullOrEmpty(facebook)) socials.Add(facebook.Contains("http") ? facebook : $"https://facebook.com/{facebook}");
                if (!string.IsNullOrEmpty(instagram)) socials.Add(instagram.Contains("http") ? instagram : $"https://instagram.com/{instagram}");
                if (!string.IsNullOrEmpty(twitter)) socials.Add(twitter.Contains("http") ? twitter : $"https://twitter.com/{twitter}");

                var socialLinks = socials.Count > 0 ? string.Join(";", socials) : null;

                businesses.Add(new Business
                {
                    GooglePlaceId = $"osm-{type}-{id}",
                    Name = name,
                    Address = address ?? "Address not listed",
                    Phone = phone,
                    Website = website,
                    Email = email,
                    Rating = 0.0,      // OSM doesn't typically list Google-like ratings
                    ReviewCount = 0,   // OSM doesn't typically list review counts
                    OpeningHours = openingHours,
                    Latitude = lat,
                    Longitude = lon,
                    GoogleMapsUrl = $"https://www.openstreetmap.org/{type}/{id}",
                    Category = category,
                    SocialLinks = socialLinks,
                    BusinessStatus = "OPERATIONAL",
                    
                    Street = string.IsNullOrEmpty(street) ? null : $"{houseNumber} {street}".Trim(),
                    City = city,
                    District = district,
                    State = state,
                    Country = country,
                    PostalCode = postcode,
                    Subcategory = subcategory
                });
            }
            catch
            {
                // Element parsing failed, skip
            }
        }

        return businesses;
    }

    private string? GetTagValue(JsonElement tags, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (tags.TryGetProperty(key, out var val))
            {
                return val.GetString();
            }
        }
        return null;
    }
}
