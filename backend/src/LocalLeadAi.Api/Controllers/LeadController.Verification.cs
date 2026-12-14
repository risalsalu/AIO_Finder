using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LocalLeadAi.Api.Controllers;

public partial class LeadController
{
    private async Task LoadContactVerification(Business b)
    {
        var db = _verificationDb;
        if (db == null) return;
        var key = $"contact-verification:{b.Id}";
        var cache = await db.ApiCaches.AsNoTracking().FirstOrDefaultAsync(c => c.CacheKey == key && c.ExpiresAt > DateTime.UtcNow);
        if (cache == null) return;
        try
        {
            var result = JsonSerializer.Deserialize<ContactVerification>(cache.ResponseJson);
            if (result?.CheckedPhone == b.Phone) b.ContactVerification = result;
        }
        catch (JsonException) { }
    }

    [HttpPost("{id}/verify-contact")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("discovery")]
    public async Task<IActionResult> VerifyContact(Guid id, [FromServices] AppDbContext db,
        [FromServices] IConfiguration config, [FromServices] IHttpClientFactory clients)
    {
        var lead = await _unitOfWork.Leads.GetWithDetailsAsync(id);
        if (lead == null || !CanAccessLead(lead)) return NotFound();
        var b = lead.Business;
        var key = config["Google:ApiKey"];
        ContactVerification result;
        if (BusinessQuality.PermanentlyClosed(b.BusinessStatus))
            result = new("Closed", "Permanently closed. Excluded from active leads and outreach.");
        else if (string.IsNullOrWhiteSpace(key))
            result = new("Unavailable", "Google Places verification is not configured. Phone ownership and operating status remain unconfirmed.");
        else
        {
            try
            {
                using var client = clients.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(15);
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText");
                request.Headers.Add("X-Goog-Api-Key", key);
                request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.location,places.businessStatus,places.internationalPhoneNumber,places.googleMapsUri");
                request.Content = JsonContent.Create(new { textQuery = $"{b.Name} {b.Address} {b.City}", maxResultCount = 5 });
                using var response = await client.SendAsync(request);
                if (!response.IsSuccessStatusCode) result = new("Unavailable", "Provider verification failed. No phone number was changed.");
                else
                {
                    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    var matches = document.RootElement.TryGetProperty("places", out var places)
                        ? places.EnumerateArray().Where(p => MatchesBusiness(p, b)).ToArray() : [];
                    if (matches.Length != 1) result = new("Unconfirmed", "No unique matching business found. Review the address and number manually.");
                    else
                    {
                        var place = matches[0];
                        var status = place.TryGetProperty("businessStatus", out var s) ? s.GetString() : null;
                        var phone = place.TryGetProperty("internationalPhoneNumber", out var p) ? p.GetString() : null;
                        var url = place.TryGetProperty("googleMapsUri", out var u) ? u.GetString() : null;
                        if (BusinessQuality.PermanentlyClosed(status))
                        {
                            b.BusinessStatus = "CLOSED_PERMANENTLY";
                            result = new("Closed", "Google Places reports permanently closed. Excluded from active leads and outreach.", phone, url);
                        }
                        else if (status != "OPERATIONAL") result = new("Unconfirmed", "Operating status is not confirmed as operational. Outreach is paused.", phone, url);
                        else if (string.IsNullOrWhiteSpace(phone)) result = new("Unconfirmed", "Google Places did not return a phone number. Ownership remains unconfirmed.", null, url);
                        else if (!BusinessQuality.PhonesMatch(b.Phone, phone)) result = new("Conflict", "Phone numbers differ. Review both sources before changing the saved number. Outreach is paused.", phone, url);
                        else result = new("Matched", "Saved phone matches Google Places for this name and location. This does not verify WhatsApp registration or ownership.", phone, url);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            { result = new("Unavailable", "Provider verification is unavailable. No phone number was changed."); }
        }
        result = result with { CheckedAt = DateTime.UtcNow, CheckedPhone = b.Phone };
        var cacheKey = $"contact-verification:{b.Id}";
        var cache = await db.ApiCaches.FirstOrDefaultAsync(c => c.CacheKey == cacheKey);
        if (cache == null) { cache = new ApiCache { CacheKey = cacheKey }; db.ApiCaches.Add(cache); }
        cache.ResponseJson = JsonSerializer.Serialize(result);
        cache.ExpiresAt = DateTime.UtcNow.AddDays(1);
        await _unitOfWork.CompleteAsync();
        await db.SaveChangesAsync();
        return Ok(result);
    }

    private static bool MatchesBusiness(JsonElement place, Business b)
    {
        static string Name(string? value) => Regex.Replace(value ?? "", "[^a-zA-Z0-9]", "").ToLowerInvariant();
        if (!place.TryGetProperty("displayName", out var display) || !display.TryGetProperty("text", out var text) || Name(text.GetString()) != Name(b.Name)) return false;
        if (b.Latitude == 0 && b.Longitude == 0 || !place.TryGetProperty("location", out var location)) return false;
        var lat = location.GetProperty("latitude").GetDouble();
        var lng = location.GetProperty("longitude").GetDouble();
        var dx = (lng - b.Longitude) * Math.Cos(b.Latitude * Math.PI / 180);
        return Math.Sqrt(Math.Pow(lat - b.Latitude, 2) + dx * dx) * 111320 <= 200;
    }
}
