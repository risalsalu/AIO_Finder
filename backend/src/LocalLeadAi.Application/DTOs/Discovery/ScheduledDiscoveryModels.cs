using System.ComponentModel.DataAnnotations;

namespace LocalLeadAi.Application.DTOs.Discovery;

public record ScheduledDiscoveryHub(string Name, string State, string Region, double Latitude, double Longitude, double RadiusKm);

public record ScheduledDiscoveryConfig
{
    public bool Enabled { get; init; } = true;
    public string Region { get; init; } = "Kerala"; // "Kerala" | "India"
    [Range(0, 23)] public int Hour { get; init; } = 9;
    [Range(0, 59)] public int Minute { get; init; } = 0;
    public string TimeZoneId { get; init; } = "India Standard Time";
    public string Service { get; init; } = "Any";
    [Range(0, 100)] public int MinScore { get; init; } = 30;
    public bool ContactableOnly { get; init; } = true;
    public string[] Categories { get; init; } =
    [
        "clinic", "dentist", "builder", "architect", "interior designer", "hotel", "resort", "homestay",
        "coaching", "wedding services", "event management", "home services", "manufacturer", "wholesale"
    ];
    public DateTime? UpdatedAt { get; init; }
}

public record UpdateScheduledDiscoveryConfigRequest(
    bool Enabled,
    [Required] string Region,
    [Range(0, 23)] int Hour,
    [Range(0, 59)] int Minute,
    string? Service = "Any",
    [Range(0, 100)] int MinScore = 30,
    bool ContactableOnly = false,
    string[]? Categories = null);

public record ScheduledPotentialLeadRecord(
    Guid BusinessId,
    string Region,
    string HubName,
    string State,
    string MatchedCategory,
    string RecommendedService,
    int RecommendedScore,
    string Confidence,
    bool HasContact,
    DateTime DiscoveredAt);

public record ScheduledDiscoveryRunSummary(
    Guid RunId,
    string Region,
    string Trigger,
    string Status,
    DateTime StartedAt,
    DateTime CompletedAt,
    int HubsTotal,
    int HubsSucceeded,
    int HubsFailed,
    int TotalBusinessesScanned,
    int PotentialLeadsCaptured,
    string? ErrorSummary = null);

public record ScheduledDiscoveryRunSnapshot(
    ScheduledDiscoveryRunSummary Summary,
    ScheduledPotentialLeadRecord[] Leads);

public record TriggerScheduledDiscoveryRequest(string? Region = null);
