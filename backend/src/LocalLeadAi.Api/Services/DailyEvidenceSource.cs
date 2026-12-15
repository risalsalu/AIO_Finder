using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalLeadAi.Domain.Entities;
using LocalLeadAi.Infrastructure.Services;

namespace LocalLeadAi.Api.Services;

public class DailyEvidenceSource(LocalAgentClient agent, IHttpClientFactory clients, IConfiguration config) : IDailyEvidenceSource
{
    public Task<AgentContactResult> DiscoverWebsiteAsync(Business b, CancellationToken ct) => agent.DiscoverContactAsync(b, ct);
    public Task<AgentAuditResult> AuditAsync(Business b, CancellationToken ct) => agent.AuditAsync(b, ct);
    public async Task<DailyBusinessEvidence> VerifyBusinessAsync(Business b, CancellationToken ct)
    {
        if (BusinessQuality.PermanentlyClosed(b.BusinessStatus)) return new("Closed", "Existing source reports permanently closed.");
        var key = config["Google:VerificationApiKey"];
        if (string.IsNullOrWhiteSpace(key)) key = config["Google:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
        {
            try
            {
                var proof = await agent.VerifyPublicAsync(b, ct);
                return new(proof.State, proof.Message, proof.Phone, proof.Website, proof.SourceUrl);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
            { return new("Unavailable", "Free public-source verification unavailable; no match inferred."); }
        }
        try
        {
            using var client = clients.CreateClient(); client.Timeout = TimeSpan.FromSeconds(12);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText");
            request.Headers.Add("X-Goog-Api-Key", key);
            request.Headers.Add("X-Goog-FieldMask", "places.displayName,places.location,places.businessStatus,places.internationalPhoneNumber,places.websiteUri,places.googleMapsUri");
            request.Content = JsonContent.Create(new { textQuery = $"{b.Name} {b.Address} {b.City}", pageSize = 5 });
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return new("Unavailable", "Independent business provider is unavailable; no identity or phone match inferred.");
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var matches = doc.RootElement.TryGetProperty("places", out var places) && places.ValueKind == JsonValueKind.Array
                ? places.EnumerateArray().Where(p => Matches(p, b)).ToArray() : [];
            if (matches.Length != 1) return new("Ambiguous", "No unique name and nearby location match; review business identity.");
            var match = matches[0];
            string? Get(string name) => match.TryGetProperty(name, out var value) ? value.GetString() : null;
            var status = Get("businessStatus");
            return new(BusinessQuality.PermanentlyClosed(status) ? "Closed" : status == "OPERATIONAL" ? "Operational" : "NotOperational",
                status == "OPERATIONAL" ? "Unique business name and location matched; provider reports operational." : "Provider does not report an operational business.",
                Get("internationalPhoneNumber"), Get("websiteUri"), Get("googleMapsUri"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        { return new("Unavailable", "Independent business verification failed; no match inferred."); }
    }

    internal static bool Matches(JsonElement p, Business b)
    {
        static string Name(string? s) => Regex.Replace(s ?? "", @"[^\p{L}\p{N}]", "").ToLowerInvariant();
        if (!p.TryGetProperty("displayName", out var d) || !d.TryGetProperty("text", out var name) || Name(name.GetString()) != Name(b.Name)) return false;
        if (b.Latitude == 0 && b.Longitude == 0 || !p.TryGetProperty("location", out var location) ||
            !location.TryGetProperty("latitude", out var lat) || !location.TryGetProperty("longitude", out var lng) ||
            !lat.TryGetDouble(out var y) || !lng.TryGetDouble(out var x)) return false;
        var dx = (x - b.Longitude) * Math.Cos(b.Latitude * Math.PI / 180);
        return Math.Sqrt(Math.Pow(y - b.Latitude, 2) + dx * dx) * 111320 <= 200;
    }
}
