using System.Text.Json;
using System.Text.Json.Serialization;
using Elmahata.Application.Common;

namespace Elmahata.API.Dates;

/// <summary>Reads and writes the times of a JSON body in UTC. Covers nullable times too.</summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String
            && UtcDateTimeText.TryParse(reader.GetString(), out var utc))
        {
            return utc;
        }

        throw new JsonException(ValidationMessages.DateTimeWithZone);
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        // The database returns times without a kind, and they are all stored in UTC.
        var utc = value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);

        writer.WriteStringValue(utc);
    }
}
