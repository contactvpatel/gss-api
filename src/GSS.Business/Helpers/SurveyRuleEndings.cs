using System.Text.Encodings.Web;
using System.Text.Json;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>SurveyFieldRuleBranch.EndingJson</c>, the page a rule that ends the survey shows.
/// </summary>
public static class SurveyRuleEndings
{
    // Stored text, never put into HTML here: Gujarati and markup are written unescaped.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowDuplicateProperties = false
    };

    /// <summary>The stored ending; null when there is none, or it can't be read or is not valid (stored data is never trusted).</summary>
    public static SurveyRuleEndingDto? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var ending = JsonSerializer.Deserialize<SurveyRuleEndingDto>(json, Options);
            return ending is not null && IsValid(ending) ? ending : null;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The ending as stored; null for none. A missing message or translation list is stored empty.</summary>
    public static string? Serialize(SurveyRuleEndingDto? ending)
    {
        if (ending is null)
        {
            return null;
        }

        return JsonSerializer.Serialize(
            ending with
            {
                Message = ending.Message ?? string.Empty,
                Translations = ending.Translations ?? new Dictionary<string, SurveyThankYouTranslationDto>()
            },
            Options);
    }

    private static bool IsValid(SurveyRuleEndingDto ending)
    {
        return !string.IsNullOrWhiteSpace(ending.Heading) && ending.Message is not null
            && ending.Translations is not null
            && ending.Translations.Values.All(t => t is not null && !string.IsNullOrWhiteSpace(t.Heading));
    }
}
