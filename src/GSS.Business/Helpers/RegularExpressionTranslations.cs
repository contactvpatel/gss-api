using System.Text.Json;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>RegularExpression.LanguageMetadata</c>, the legacy JSON <c>{"gu":{"ValidationMessage":"..."}}</c>,
/// as translations.
/// </summary>
public static class RegularExpressionTranslations
{
    /// <summary>Language codes a regular expression's message can be translated into.</summary>
    public static readonly IReadOnlyList<string> SupportedLanguages = ["gu"];

    private const string MessageField = "ValidationMessage";

    /// <summary>The translations in the stored JSON; null when there are none or the text is not the expected JSON (legacy data is never trusted).</summary>
    public static IReadOnlyDictionary<string, RegularExpressionTranslationDto>? Parse(string? languageMetadata)
    {
        if (string.IsNullOrWhiteSpace(languageMetadata))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(languageMetadata);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            Dictionary<string, RegularExpressionTranslationDto> result = [];
            foreach (var language in document.RootElement.EnumerateObject())
            {
                if (language.Value.ValueKind == JsonValueKind.Object
                    && language.Value.TryGetProperty(MessageField, out var message)
                    && message.ValueKind == JsonValueKind.String)
                {
                    result[language.Name] = new RegularExpressionTranslationDto { ValidationMessage = message.GetString()! };
                }
            }

            return result.Count == 0 ? null : result;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The JSON to store: null for null (keep the current value on update), <c>{}</c> for none, else the legacy shape.</summary>
    public static string? Serialize(IReadOnlyDictionary<string, RegularExpressionTranslationDto>? translations)
    {
        if (translations is null)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var (language, translation) in translations)
            {
                writer.WriteStartObject(language);
                writer.WriteString(MessageField, translation.ValidationMessage);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
