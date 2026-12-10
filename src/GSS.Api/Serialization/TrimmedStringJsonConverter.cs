using System.Text.Json;
using System.Text.Json.Serialization;

namespace GSS.Api.Serialization;

/// <summary>
/// Reads every JSON string value of a request without leading or trailing whitespace, so "Yes " is stored, compared
/// and checked for duplicates as "Yes", and a blank value is empty. Writes strings as they are. Object property names
/// and dictionary keys (language codes) are not values and stay as sent.
/// </summary>
public sealed class TrimmedStringJsonConverter : JsonConverter<string>
{
    /// <inheritdoc />
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetString()?.Trim();
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value);
    }
}
