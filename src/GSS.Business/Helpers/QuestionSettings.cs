using System.Text.Json;
using System.Text.Json.Serialization;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>Question.Settings</c>, the JSON of a question's type options, e.g.
/// <c>{"decimalPlaces":2,"currencyCode":"INR"}</c>.
/// </summary>
public static class QuestionSettings
{
    /// <summary>Decimal places when a Decimal or Currency question sets none.</summary>
    public const int DefaultDecimalPlaces = 2;

    /// <summary>The most decimal places a question can ask for.</summary>
    public const int MaxDecimalPlaces = 6;

    /// <summary>Currency when a Currency question sets none.</summary>
    public const string DefaultCurrencyCode = "USD";

    /// <summary>Longest terms text of a Consent question.</summary>
    public const int TermsTextMaxLength = 4000;

    /// <summary>Longest terms link of a Consent question.</summary>
    public const int TermsUrlMaxLength = 2000;

    /// <summary>Symbols of a Rating Star question that sets none (the legacy app's five stars).</summary>
    public const int DefaultRatingCount = 5;

    /// <summary>The fewest symbols a Rating Star question can have.</summary>
    public const int MinRatingCount = 3;

    /// <summary>The most symbols a Rating Star question can have.</summary>
    public const int MaxRatingCount = 10;

    /// <summary>The symbols a Rating Star question can be rated with; a star when it sets none.</summary>
    public static readonly IReadOnlyList<string> RatingIcons = ["star", "heart", "thumb"];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>The settings in the stored JSON; null when there are none or the text is not the expected JSON.</summary>
    public static QuestionSettingsDto? Parse(string? settings)
    {
        if (string.IsNullOrWhiteSpace(settings))
        {
            return null;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<QuestionSettingsDto>(settings, Options);
            return parsed is null || parsed == new QuestionSettingsDto() ? null : parsed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The JSON to store: null for null (keep the current value on update), <c>{}</c> for no settings.</summary>
    public static string? Serialize(QuestionSettingsDto? settings)
    {
        if (settings is null)
        {
            return null;
        }

        var trimmed = settings with
        {
            CurrencyCode = Blank(settings.CurrencyCode)?.ToUpperInvariant(),
            TermsText = Blank(settings.TermsText),
            TermsUrl = Blank(settings.TermsUrl),
            RatingIcon = Blank(settings.RatingIcon)?.ToLowerInvariant()
        };
        return JsonSerializer.Serialize(trimmed, Options);
    }

    /// <summary>The decimal places a Decimal or Currency answer may have.</summary>
    public static int DecimalPlaces(QuestionSettingsDto? settings)
    {
        return settings?.DecimalPlaces is { } places and >= 0 and <= MaxDecimalPlaces ? places : DefaultDecimalPlaces;
    }

    /// <summary>How many symbols a Rating Star question has: its setting, else 5.</summary>
    public static int RatingCount(QuestionSettingsDto? settings)
    {
        return settings?.RatingCount is { } count and >= MinRatingCount and <= MaxRatingCount ? count : DefaultRatingCount;
    }

    private static string? Blank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
