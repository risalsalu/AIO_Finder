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
        _httpClient.Timeout = TimeSpan.FromSeconds(15);
    }

    public async Task<IReadOnlyList<Business>> SearchNearbyAsync(string category, double latitude, double longitude, double radiusInKm)
    {
        var cat = category.ToLower().Trim();
        var radiusInMeters = radiusInKm * 1000;
        var osmQuery = BuildOverpassQuery(category, latitude, longitude, radiusInMeters);
        Console.WriteLine($"Generated Overpass Query:\n{osmQuery}");

        var endpoints = new[]
        {
            "https://overpass.osm.ch/api/interpreter",
            "https://overpass.kumi.systems/api/interpreter",
            "https://lz4.overpass-api.de/api/interpreter",
            "https://overpass-api.de/api/interpreter"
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
                    if (results.Count > 0)
                    {
                        Console.WriteLine($"Overpass Search succeeded with endpoint: {endpoint}. Found {results.Count} results.");
                        return results;
                    }
                }
                Console.WriteLine($"Endpoint {endpoint} returned status: {response.StatusCode}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Overpass Search Exception for {endpoint}: {ex.Message}");
            }
        }

        Console.WriteLine("All Overpass API endpoints returned empty results or failed.");
        return Array.Empty<Business>();
    }

    private IReadOnlyList<Business> GetSimulatedBusinesses(string category, double centerLat, double centerLng, double radiusInKm)
    {
        var allSimulated = new List<Business>
        {
            new Business
            {
                Name = "Diet & Calorie Kitchen Kochi",
                Latitude = 10.0125,
                Longitude = 76.3385,
                Phone = "+91 98765 43210",
                Website = "http://dietcaloriekitchen.com",
                Address = "Civil Line Rd, Kakkanad, Kochi, Kerala 682030",
                Rating = 4.5,
                ReviewCount = 120,
                Subcategory = "Healthy, Diet",
                GooglePlaceId = "mock_diet_calorie_kitchen",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "FitFeast Meal Subscriptions",
                Latitude = 10.0210,
                Longitude = 76.3480,
                Phone = "+91 98765 43211",
                Website = "http://fitfeastkochi.in",
                Address = "Vazhakkala, Kakkanad, Kochi, Kerala 682021",
                Rating = 4.2,
                ReviewCount = 85,
                Subcategory = "Healthy, Diet, Meal Prep",
                GooglePlaceId = "mock_fitfeast_meals",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "Keto & Protein Meals Kochi",
                Latitude = 10.0050,
                Longitude = 76.3290,
                Phone = "+91 98765 43212",
                Website = "",
                Address = "Palarivattom, Kochi, Kerala 682025",
                Rating = 4.6,
                ReviewCount = 64,
                Subcategory = "Keto, Protein, Healthy",
                GooglePlaceId = "mock_keto_protein_meals",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "Healthy Tiffin Services Kakkanad",
                Latitude = 10.0195,
                Longitude = 76.3550,
                Phone = "+91 98765 43213",
                Website = "http://healthytiffinkakkanad.com",
                Address = "Infopark Expressway, Kakkanad, Kochi, Kerala 682030",
                Rating = 4.0,
                ReviewCount = 45,
                Subcategory = "Tiffin, Healthy, Indian",
                GooglePlaceId = "mock_healthy_tiffin",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "Nutri-Meal Delivery Kochi",
                Latitude = 10.0350,
                Longitude = 76.3620,
                Phone = "+91 98765 43214",
                Website = "http://nutrimealdelivery.com",
                Address = "Edachira, Kakkanad, Kochi, Kerala 682030",
                Rating = 4.4,
                ReviewCount = 110,
                Subcategory = "Nutrition, Meal Delivery, Healthy",
                GooglePlaceId = "mock_nutri_meal",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "Calorie Counter Healthy Cafe",
                Latitude = 10.0150,
                Longitude = 76.3400,
                Phone = "+91 98765 43215",
                Website = "",
                Address = "Seaport - Airport Rd, Kakkanad, Kochi, Kerala 682037",
                Rating = 4.3,
                ReviewCount = 210,
                Subcategory = "Cafe, Calorie Counter, Healthy",
                GooglePlaceId = "mock_calorie_counter",
                Category = "Cafe"
            },
            new Business
            {
                Name = "WeightLoss Meal Prep Co.",
                Latitude = 10.0110,
                Longitude = 76.3450,
                Phone = "+91 98765 43216",
                Website = "http://weightlossmealprep.in",
                Address = "Thrikkakara, Kakkanad, Kochi, Kerala 682021",
                Rating = 4.1,
                ReviewCount = 38,
                Subcategory = "Weight Loss, Healthy, Meal Prep",
                GooglePlaceId = "mock_weightloss_meal",
                Category = "Restaurant"
            },
            new Business
            {
                Name = "The Organic Food Lab",
                Latitude = 10.0175,
                Longitude = 76.3350,
                Phone = "+91 98765 43217",
                Website = "http://organicfoodlab.com",
                Address = "Kakkanad West, Kochi, Kerala 682030",
                Rating = 4.7,
                ReviewCount = 155,
                Subcategory = "Organic, Healthy, Food",
                GooglePlaceId = "mock_organic_food_lab",
                Category = "Restaurant"
            }
        };

        var matched = new List<Business>();
        var catLower = category.ToLower();
        var terms = catLower.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var b in allSimulated)
        {
            // Calculate distance to center using Haversine
            double d = CalculateHaversineDistance(centerLat, centerLng, b.Latitude, b.Longitude);
            if (d <= radiusInKm)
            {
                b.Distance = d;
                
                // Match criteria: category is a broad match, or any split term matches name, subcategory, address or category
                bool isMatch = terms.Length == 0 || terms.Any(t => 
                    (b.Name ?? "").ToLower().Contains(t) || 
                    (b.Subcategory ?? "").ToLower().Contains(t) || 
                    (b.Address ?? "").ToLower().Contains(t) ||
                    (b.Category ?? "").ToLower().Contains(t)
                );

                if (isMatch)
                {
                    matched.Add(b);
                }
            }
        }

        return matched;
    }

    private double CalculateHaversineDistance(double lat1, double lon1, double lat2, double lon2)
    {
        var R = 6371.0; // Earth radius in km
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    private string BuildOverpassQuery(string category, double lat, double lon, double radius)
    {
        var queryFilters = GetOsmFilters(category);
        
        var nodeFilters = string.Join("\n", queryFilters.Select(f => $"  node{f}(around:{radius},{lat},{lon});"));
        var wayFilters = string.Join("\n", queryFilters.Select(f => $"  way{f}(around:{radius},{lat},{lon});"));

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
            default:
                var terms = cat.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                               .Select(t => System.Text.RegularExpressions.Regex.Escape(t))
                               .ToList();
                if (terms.Count > 0)
                {
                    var regex = string.Join("|", terms);
                    filters.Add($"[\"amenity\"~\"clinic|hospital|doctors|dentist|pharmacy\"][\"name\"~\"{regex}\",i]");
                    filters.Add($"[\"healthcare\"][\"name\"~\"{regex}\",i]");
                    filters.Add($"[\"healthcare:speciality\"~\"{regex}\",i]");
                    filters.Add($"[\"amenity\"~\"restaurant|cafe|fast_food|food_court|deli|marketplace|clinic|hospital\"][\"name\"~\"{regex}\",i]");
                }
                else
                {
                    filters.Add($"[\"amenity\"~\"clinic|hospital|doctors|dentist\"][\"name\"~\"{System.Text.RegularExpressions.Regex.Escape(cat)}\",i]");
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
