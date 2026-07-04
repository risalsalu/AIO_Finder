using System;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;
using LocalLeadAi.Infrastructure.Services;
using Microsoft.Extensions.Logging;

namespace LocalLeadAi.IntegrationTests;

public class UnitTest1
{
    [Fact]
    public async Task TestNominatimReverseGeocoding()
    {
        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Add("User-Agent", "LocalLeadAi-Test/1.0");
        var service = new LocationService(httpClient, new DummyLogger<LocationService>());

        // Kochi coordinates
        double latitude = 9.9816;
        double longitude = 76.2999;

        var result = await service.ReverseGeocodeAsync(latitude, longitude);

        Assert.NotNull(result);
        Assert.Contains("India", result.Country ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TestOverpassNearbySearch()
    {
        using var httpClient = new HttpClient();
        httpClient.DefaultRequestHeaders.Add("User-Agent", "LocalLeadAi-Test/1.0");
        var service = new OverpassSearchService(httpClient);

        // Cafe search near Kochi
        var result = await service.SearchNearbyAsync("cafe", 9.9816, 76.2999, 5.0);

        Assert.NotNull(result);
        // Overpass queries return actual cafes. There should be at least one cafe inside 5KM of Kochi.
        Assert.NotEmpty(result);
        foreach (var biz in result)
        {
            Assert.False(string.IsNullOrEmpty(biz.Name));
            Assert.Equal("cafe", biz.Category);
        }
    }
}

public class DummyLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => false;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
}