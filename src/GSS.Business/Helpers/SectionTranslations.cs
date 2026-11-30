using System.Text.Json;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>Section.LanguageMetadata</c>, the legacy JSON <c>{"gu":{"Name":"...","Description":"..."}}</c>, as
/// translations. The legacy editor always writes both fields, an empty description as <c>""</c>, and reads both back.
/// </summary>
public static class SectionTranslations
{
    /// <summary>Language codes a section can be translated into.</summary>
    public static readonly IReadOnlyList<string> SupportedLanguages = ["gu"];

    private const string NameField = "Name";
    private const string DescriptionField = "Description";

    /// <summary>
    /// The translations in the stored JSON; null when there are none or the text is not the expected JSON (legacy data is
    /// never trusted). A language without a name is left out; a blank description reads as none.
    /// </summary>
    public static IReadOnlyDictionary<string, SectionTranslationDto>? Parse(string? languageMetadata)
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

            Dictionary<string, SectionTranslationDto> result = [];
            foreach (var language in document.RootElement.EnumerateObject())
            {
                if (language.Value.ValueKind == JsonValueKind.Object
                    && language.Value.TryGetProperty(NameField, out var name)
                    && name.ValueKind == JsonValueKind.String)
                {
                    string? description = language.Value.TryGetProperty(DescriptionField, out var text) && text.ValueKind == JsonValueKind.String
                        ? text.GetString()
                        : null;
                    result[language.Name] = new SectionTranslationDto
                    {
                        Name = name.GetString()!,
                        Description = string.IsNullOrWhiteSpace(description) ? null : description
                    };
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
    public static string? Serialize(IReadOnlyDictionary<string, SectionTranslationDto>? translations)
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
                writer.WriteString(NameField, translation.Name);
                writer.WriteString(DescriptionField, translation.Description ?? string.Empty);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
