using System.Text.Json;
using LocalLeadAi.Api.Serialization;

namespace LocalLeadAi.UnitTests;

public class ReminderSerializationTests
{
    private static JsonSerializerOptions Options() { var options = new JsonSerializerOptions(); options.Converters.Add(new UtcDateTimeJsonConverter()); return options; }

    [Fact]
    public void SqlServerUtcTimestampRetainsExplicitTimezoneInJson()
    {
        var fromDatabase = new DateTime(2026, 12, 13, 5, 0, 0, DateTimeKind.Unspecified);
        var json = JsonSerializer.Serialize(new { ReminderDate = (DateTime?)fromDatabase }, Options());
        Assert.Contains("2026-12-13T05:00:00Z", json);
        var instant = JsonSerializer.Deserialize<Dictionary<string, DateTime?>>(json, Options())!["ReminderDate"]!.Value;
        Assert.Equal(DateTimeKind.Utc, instant.Kind);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 10, 30, 0, TimeSpan.FromHours(5.5)).UtcDateTime, instant);
    }

    [Fact]
    public void ExplicitIncomingOffsetPreservesItsInstant()
    {
        var value = JsonSerializer.Deserialize<DateTime>("\"2026-12-13T10:30:00+05:30\"", Options());
        Assert.Equal(new DateTime(2026, 12, 13, 5, 0, 0, DateTimeKind.Utc), value.ToUniversalTime());
    }
}
