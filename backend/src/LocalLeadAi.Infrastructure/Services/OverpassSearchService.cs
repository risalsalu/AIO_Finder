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
        _httpClient.Timeout = TimeSpan.FromSeconds(35);
    }

    public async Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm)
    {
        var cat = category.ToLower().Trim();
        var radiusInMeters = radiusInKm * 1000;
        var osmQuery = BuildOverpassQuery(category, latitude, longitude, radiusInMeters);
        Console.WriteLine($"Generated Overpass Query:\n{osmQuery}");

        var endpoints = new[]
        {
            // Public instances documented for application use. The main .de
            // instance now discourages/prohibits commercial application traffic.
            "https://maps.vk.com/osm/tools/overpass/api/interpreter",
            "https://overpass.private.coffee/api/interpreter"
        };

        foreach (var endpoint in endpoints)
        {
            try
            {
                Console.WriteLine($"Trying Overpass API endpoint: {endpoint}");
                var url = $"{endpoint}?data={Uri.EscapeDataString(osmQuery)}";

                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var jsonString = await response.Content.ReadAsStringAsync();
                    var results = ParseOverpassResponse(jsonString, category);
                    Console.WriteLine($"Overpass Search succeeded with endpoint: {endpoint}. Found {results.Count} results.");
                    return results;
                }
                Console.WriteLine($"Endpoint {endpoint} returned status: {response.StatusCode}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Overpass Search Exception for {endpoint}: {ex.Message}");
            }
        }

        Console.WriteLine("All Overpass API endpoints returned empty results or failed.");
        throw new HttpRequestException("All Overpass providers are currently unavailable.");
    }

    private string BuildOverpassQuery(string category, double lat, double lon, double radius)
    {
        var queryFilters = GetOsmFilters(category);
        
        var area = FormattableString.Invariant($"(around:{radius},{lat},{lon});");
        var nodeFilters = string.Join("\n", queryFilters.Select(f => $"  node{f}{area}"));
        var wayFilters = string.Join("\n", queryFilters.Select(f => $"  way{f}{area}"));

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
            case "cafe":
            case "restaurant":
            case "pharmacy":
            case "school":
                filters.Add($"[\"amenity\"=\"{cat}\"]");
                break;
            case "bakery":
            case "supermarket":
            case "electronics":
                filters.Add($"[\"shop\"=\"{cat}\"]");
                break;
            case "travel_agency":
                filters.Add("[\"shop\"=\"travel_agency\"]");
                filters.Add("[\"office\"=\"travel_agent\"]");
                break;
            case "salon":
            case "beauty salon":
            case "hairdresser":
                filters.Add("[\"shop\"~\"^(hairdresser|beauty)$\"]");
                break;
            case "wholesale":
                filters.Add("[\"shop\"~\"^(wholesale|trade)$\"]");
                break;
            case "coaching":
                filters.Add("[\"amenity\"=\"training\"]");
                filters.Add("[\"education\"=\"training\"]");
                filters.Add("[\"office\"=\"tutoring\"]");
                filters.Add("[\"amenity\"~\"school|college\"][\"name\"~\"Coaching|Tuition|Academy\",i]");
                break;
            case "logistics":
                filters.Add("[\"office\"=\"logistics\"]");
                filters.Add("[\"office\"][\"name\"~\"Logistics|Freight|Cargo\",i]");
                break;
            case "clinic":
                filters.Add("[\"amenity\"=\"clinic\"]");
                filters.Add("[\"amenity\"=\"doctors\"]");
                filters.Add("[\"healthcare\"=\"clinic\"]");
                filters.Add("[\"healthcare\"=\"doctor\"]");
                break;
            case "hospital":
                filters.Add("[\"amenity\"=\"hospital\"]");
                filters.Add("[\"healthcare\"=\"hospital\"]");
                break;
            case "dental clinic":
            case "dental":
            case "dentist":
                filters.Add("[\"amenity\"=\"dentist\"]");
                filters.Add("[\"healthcare\"=\"dentist\"]");
                filters.Add("[\"healthcare:speciality\"=\"dentistry\"]");
                filters.Add("[\"amenity\"~\"clinic|doctors\"][\"name\"~\"Dental|Dentist|Teeth|Orthodontic|Tooth|Smiles|Dento\",i]");
                filters.Add("[\"healthcare\"~\"clinic|centre\"][\"name\"~\"Dental|Dentist|Teeth|Orthodontic|Tooth|Smiles|Dento\",i]");
                break;
            case "medical center":
            case "medical centre":
                filters.Add("[\"healthcare\"~\"centre|center\"]");
                filters.Add("[\"amenity\"~\"clinic|hospital\"][\"name\"~\"Medical|Medicare|Health|Polyclinic\",i]");
                filters.Add("[\"healthcare\"~\"clinic\"][\"name\"~\"Medical|Medicare|Health|Polyclinic\",i]");
                break;
            case "diagnostic center":
            case "diagnostic centre":
            case "diagnostic":
                filters.Add("[\"healthcare\"~\"laboratory|diagnostic|blood_bank\"]");
                filters.Add("[\"amenity\"~\"clinic|doctors\"][\"name\"~\"Diagnostic|Scan|Imaging|Lab|Pathology|MRI|CT|X-Ray|Blood Test|Ultrasonic\",i]");
                filters.Add("[\"healthcare\"~\"clinic|centre\"][\"name\"~\"Diagnostic|Scan|Imaging|Lab|Pathology|MRI|CT|X-Ray|Blood Test|Ultrasonic\",i]");
                break;
            case "physiotherapy clinic":
            case "physiotherapy":
            case "physio":
                filters.Add("[\"healthcare\"~\"physiotherapy|rehabilitation\"]");
                filters.Add("[\"healthcare:speciality\"=\"physiotherapy\"]");
                filters.Add("[\"amenity\"~\"clinic|doctors\"][\"name\"~\"Physio|Physiotherapy|Rehab|Rehabilitation|Physical Therapy\",i]");
                break;
            case "eye hospital":
            case "eye clinic":
            case "ophthalmology":
                filters.Add("[\"healthcare:speciality\"~\"ophthalmology|optometry\"]");
                filters.Add("[\"amenity\"~\"clinic|hospital|doctors\"][\"name\"~\"Eye|Ophthalmology|Vision|Sight|Retina|Lasik|Optometry|Nethralaya|Netra\",i]");
                break;
            case "ent clinic":
            case "ent":
                filters.Add("[\"healthcare:speciality\"=\"ent\"]");
                filters.Add("[\"amenity\"~\"clinic|doctors\"][\"name\"~\"ENT|Ear|Nose|Throat|Otology|Otolaryngology\",i]");
                break;
            case "skin clinic":
            case "dermatology":
            case "derma":
                filters.Add("[\"healthcare:speciality\"~\"dermatology|cosmetology\"]");
                filters.Add("[\"amenity\"~\"clinic|doctors\"][\"name\"~\"Skin|Derma|Dermatology|Cosmetology|Aesthetic|Laser\",i]");
                break;
            case "orthopedic clinic":
            case "orthopaedic clinic":
            case "orthopedics":
            case "orthopaedics":
                filters.Add("[\"healthcare:speciality\"~\"orthopaedics|orthopedics\"]");
                filters.Add("[\"amenity\"~\"clinic|hospital|doctors\"][\"name\"~\"Ortho|Orthopedic|Orthopaedic|Bone|Joint|Spine\",i]");
                break;
            case "pediatric clinic":
            case "paediatric clinic":
            case "pediatrics":
            case "paediatrics":
                filters.Add("[\"healthcare:speciality\"~\"paediatrics|pediatrics\"]");
                filters.Add("[\"amenity\"~\"clinic|hospital|doctors\"][\"name\"~\"Pediatric|Paediatric|Child|Children|Kids|Baby|Newborn\",i]");
                break;
            case "cardiology clinic":
            case "cardiology":
                filters.Add("[\"healthcare:speciality\"=\"cardiology\"]");
                filters.Add("[\"amenity\"~\"clinic|hospital|doctors\"][\"name\"~\"Cardio|Cardiology|Heart|Cardiac\",i]");
                break;
            case "gym":
            case "fitness center":
            case "fitness centre":
            case "fitness club":
                filters.Add("[\"leisure\"=\"fitness_centre\"]");
                filters.Add("[\"leisure\"=\"sports_centre\"]");
                filters.Add("[\"building\"=\"gym\"]");
                filters.Add("[\"leisure\"~\"fitness_centre|sports_centre\"][\"name\"~\"Gym|Fitness|Workout|Powerhouse|Iron|Muscle|Shape\",i]");
                break;
            case "crossfit":
                filters.Add("[\"leisure\"=\"fitness_centre\"][\"name\"~\"CrossFit|Cross-Fit|Functional\",i]");
                filters.Add("[\"sport\"=\"crossfit\"]");
                break;
            case "yoga studio":
            case "yoga":
                filters.Add("[\"leisure\"=\"fitness_centre\"][\"name\"~\"Yoga|Yogic|Pranayama|Meditation|Asana\",i]");
                filters.Add("[\"sport\"=\"yoga\"]");
                filters.Add("[\"amenity\"=\"studio\"][\"name\"~\"Yoga\",i]");
                break;
            case "zumba studio":
            case "zumba":
                filters.Add("[\"leisure\"=\"fitness_centre\"][\"name\"~\"Zumba|Dance Fitness|Aerobics\",i]");
                filters.Add("[\"sport\"=\"fitness\"][\"name\"~\"Zumba\",i]");
                break;
            case "martial arts academy":
            case "martial arts":
                filters.Add("[\"leisure\"=\"sports_centre\"][\"name\"~\"Martial Arts|Karate|Taekwondo|Judo|Kung Fu|Kalari|Kalaripayattu|Boxing|MMA|Kickboxing\",i]");
                filters.Add("[\"sport\"~\"karate|taekwondo|judo|martial_arts|boxing|kalaripayattu\"]");
                break;
            case "hotel":
            case "resort":
            case "homestay":
            case "lodge":
            case "luxury hotel":
            case "business hotel":
                filters.Add("[\"tourism\"=\"hotel\"]");
                filters.Add("[\"tourism\"=\"guest_house\"]");
                filters.Add("[\"tourism\"=\"hostel\"]");
                filters.Add("[\"tourism\"=\"chalet\"]");
                filters.Add("[\"tourism\"~\"hotel|guest_house|hostel|resort|apartment\"]");
                break;
            case "builder":
            case "construction contractor":
            case "contractor":
                filters.Add("[\"office\"~\"^(construction_company|architect)$\"]");
                filters.Add("[\"craft\"~\"^(builder|building_contractor)$\"]");
                break;
            case "architect":
                filters.Add("[\"office\"=\"architect\"]");
                break;
            case "interior designer":
                filters.Add("[\"office\"~\"^(interior_design|interior_designer)$\"]");
                filters.Add("[\"craft\"=\"interior_decorator\"]");
                break;
            case "wedding services":
            case "event management":
                filters.Add("[\"office\"~\"^(event_management|event_planner|wedding_planner)$\"]");
                filters.Add("[\"craft\"=\"photographer\"]");
                break;
            case "home services":
                filters.Add("[\"craft\"~\"^(plumber|electrician|hvac|cleaning|pest_control|building_maintenance)$\"]");
                break;
            case "manufacturer":
                filters.Add("[\"office\"~\"^(manufacturer|manufacturing)$\"]");
                filters.Add("[\"man_made\"=\"works\"][\"name\"]");
                break;
            case "all":
            case "all businesses":
            case "any":
            case "*":
                filters.Add("[\"shop\"][\"name\"]");
                filters.Add("[\"office\"][\"name\"]");
                filters.Add("[\"craft\"][\"name\"]");
                filters.Add("[\"amenity\"~\"restaurant|cafe|bakery|fast_food|clinic|hospital|dentist|pharmacy|bank|school|college|training|fuel|car_wash|veterinary\"][\"name\"]");
                filters.Add("[\"tourism\"~\"hotel|guest_house|resort|hostel\"][\"name\"]");
                filters.Add("[\"leisure\"~\"fitness_centre|sports_centre\"][\"name\"]");
                break;
            default:
                var terms = cat.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                               .Select(t => System.Text.RegularExpressions.Regex.Escape(t))
                               .ToList();
                if (terms.Count > 0)
                {
                    var regex = JsonSerializer.Serialize(string.Join("|", terms));
                    filters.Add($"[\"shop\"~{regex},i]");
                    filters.Add($"[\"office\"~{regex},i]");
                    filters.Add($"[\"craft\"~{regex},i]");
                    filters.Add($"[\"amenity\"~{regex},i]");
                    filters.Add($"[\"shop\"][\"name\"~{regex},i]");
                    filters.Add($"[\"office\"][\"name\"~{regex},i]");
                    filters.Add($"[\"craft\"][\"name\"~{regex},i]");
                    filters.Add($"[\"amenity\"][\"name\"~{regex},i]");
                    filters.Add($"[\"tourism\"][\"name\"~{regex},i]");
                    filters.Add($"[\"leisure\"][\"name\"~{regex},i]");
                    filters.Add($"[\"healthcare\"][\"name\"~{regex},i]");
                }
                else
                {
                    filters.Add("[\"shop\"][\"name\"]");
                    filters.Add("[\"office\"][\"name\"]");
                }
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
                if (GetTagValue(tagsProp, "disused", "abandoned", "demolished") == "yes" ||
                    BusinessQuality.PermanentlyClosed(GetTagValue(tagsProp, "business:status"))) continue;
                var phone = GetTagValue(tagsProp, "phone", "contact:phone", "mobile", "contact:mobile");
                var website = GetTagValue(tagsProp, "website", "contact:website", "url", "contact:url");
                var email = GetTagValue(tagsProp, "email", "contact:email");
                var openingHours = GetTagValue(tagsProp, "opening_hours");
                var category = GetTagValue(tagsProp, "amenity", "shop", "tourism", "office", "craft", "healthcare")
                    ?? (GetTagValue(tagsProp, "man_made") == "works" ? "manufacturer" : defaultCategory);

                // Resolve Address
                var street = GetTagValue(tagsProp, "addr:street");
                var houseNumber = GetTagValue(tagsProp, "addr:housenumber");
                var city = GetTagValue(tagsProp, "addr:city");
                var postcode = GetTagValue(tagsProp, "addr:postcode");
                var district = GetTagValue(tagsProp, "addr:district", "addr:suburb");
                var state = GetTagValue(tagsProp, "addr:state");
                var country = GetTagValue(tagsProp, "addr:country");
                var subcategory = GetTagValue(tagsProp, "healthcare:speciality", "office", "craft", "shop", "amenity", "tourism");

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
                    BusinessStatus = GetTagValue(tagsProp, "business:status"),
                    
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
