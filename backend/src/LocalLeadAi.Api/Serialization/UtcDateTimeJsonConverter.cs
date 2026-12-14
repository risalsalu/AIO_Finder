using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalLeadAi.Api.Serialization;

// SQL Server drops DateTime.Kind when materializing UTC timestamps. Keep the
// timezone explicit on the wire so browsers do not reinterpret them as local time.
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime());
}
