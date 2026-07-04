using System.Collections.Generic;
using System.Threading.Tasks;

namespace LocalLeadAi.Application.Interfaces;

public class GeocodeResult
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
    public string? TimeZone { get; set; }
}

public class LocationSuggestion
{
    public string DisplayName { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PostalCode { get; set; }
}

public interface ILocationService
{
    Task<GeocodeResult?> ReverseGeocodeAsync(double latitude, double longitude);
    Task<IReadOnlyList<LocationSuggestion>> SearchLocationAsync(string query);
}
