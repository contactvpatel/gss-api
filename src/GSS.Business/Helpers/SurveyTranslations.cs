using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>Survey.LanguageMetadata</c>, the legacy JSON <c>{"gu":{"Name":"...","Description":"..."}}</c>.
/// Content the API does not know (other languages, other properties) is kept.
/// </summary>
public static class SurveyTranslations
{
    /// <summary>Language codes a survey can be translated into.</summary>
    public static readonly IReadOnlyList<string> SupportedLanguages = ["gu"];

    private const string NameField = "Name";
    private const string DescriptionField = "Description";

    // Stored text, never put into HTML here: written as the legacy app writes it, Gujarati and markup unescaped.
    private static readonly JsonSerializerOptions WriteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // A repeated property would otherwise fail later, when the object is first used.
    private static readonly JsonDocumentOptions ReadOptions = new() { AllowDuplicateProperties = false };

    /// <summary>The supported translations in the stored JSON; empty when there are none or the text can't be read (legacy data is never trusted).</summary>
    public static IReadOnlyDictionary<string, SurveyTranslationDto> Parse(string? languageMetadata)
    {
        Dictionary<string, SurveyTranslationDto> result = [];
        if (Read(languageMetadata) is not { } root)
        {
            return result;
        }

        foreach (string language in SupportedLanguages)
        {
            if (root[language] is not JsonObject entry)
            {
                continue;
            }

            string? name = Text(entry, NameField);
            string? description = Text(entry, DescriptionField);
            if (name is not null || description is not null)
            {
                result[language] = new SurveyTranslationDto { Name = name ?? string.Empty, Description = description ?? string.Empty };
            }
        }

        return result;
    }

    /// <summary>
    /// The JSON to store: the stored object (a new one when it can't be read) with each supported language set from
    /// <paramref name="translations"/>, or removed when it is not among them.
    /// </summary>
    public static string Serialize(string? stored, IReadOnlyDictionary<string, SurveyTranslationDto> translations)
    {
        ArgumentNullException.ThrowIfNull(translations);

        var root = Read(stored) ?? [];
        foreach (string language in SupportedLanguages)
        {
            if (!translations.TryGetValue(language, out var translation))
            {
                root.Remove(language);
                continue;
            }

            if (root[language] is not JsonObject entry)
            {
                entry = [];
                root[language] = entry;
            }

            entry[NameField] = translation.Name;
            entry[DescriptionField] = translation.Description;
        }

        return root.ToJsonString(WriteOptions);
    }

    /// <summary>The stored text as an object; null when it is blank, not JSON, or not an object.</summary>
    private static JsonObject? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json, documentOptions: ReadOptions) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The property's text; null when it is missing, not a string, or not valid Unicode.</summary>
    private static string? Text(JsonObject entry, string property)
    {
        if (entry[property] is not JsonValue value || value.GetValueKind() != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return value.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
