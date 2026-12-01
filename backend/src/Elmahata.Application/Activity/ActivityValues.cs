using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Elmahata.Application.Activity;

/// <summary>
/// Turns the values of a record into JSON. A secret or the content of a file is refused,
/// because records are never changed or deleted, so a leaked value would stay for good.
/// </summary>
internal static class ActivityValues
{
    private static readonly string[] SecretNames = ["password", "token", "secret", "hash"];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        // Arabic text stays readable in the database.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter(), new RefusedFileContentConverter() },
    };

    public static string? Serialize(object? values)
    {
        if (values is null)
        {
            return null;
        }

        var json = JsonSerializer.Serialize(values, values.GetType(), Options);

        using var document = JsonDocument.Parse(json);
        RefuseSecrets(document.RootElement);

        return json;
    }

    private static void RefuseSecrets(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RefuseSecrets(item);
            }
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in element.EnumerateObject())
        {
            // A yes or no, such as "mustChangePassword", reveals no secret.
            var mayHoldSecret = property.Value.ValueKind
                is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null);

            if (mayHoldSecret && SecretNames.Any(
                name => property.Name.Contains(name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"The value '{property.Name}' must not be written to the activity log.");
            }

            RefuseSecrets(property.Value);
        }
    }

    private sealed class RefusedFileContentConverter : JsonConverter<byte[]>
    {
        public override byte[] Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options) =>
            throw new NotSupportedException("Activity values are only written.");

        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
            throw new InvalidOperationException(
                "The content of a file must not be written to the activity log.");
    }
}
