using System.Text.Encodings.Web;
using System.Text.Json;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads and writes <c>SurveyDesign.ThankYouJson</c>, the survey's thank-you page.
/// </summary>
public static class SurveyThankYou
{
    /// <summary>Most characters of a heading.</summary>
    public const int HeadingMaxLength = 120;

    /// <summary>Most characters of a message.</summary>
    public const int MessageMaxLength = 1000;

    /// <summary>The pictures the page can show above its heading.</summary>
    public static readonly IReadOnlyList<string> Pictures = ["none", "check", "header"];

    /// <summary>The page of a survey whose design was never saved.</summary>
    public static readonly SurveyThankYouDto Default = new()
    {
        Heading = "Thank you",
        Message = "Your response has been recorded.",
        Picture = "check",
        ShowClose = true
    };

    // Stored text, never put into HTML here: Gujarati and markup are written unescaped.
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowDuplicateProperties = false
    };

    /// <summary>The stored page; the default when it can't be read or is not valid (stored data is never trusted).</summary>
    public static SurveyThankYouDto Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Default;
        }

        try
        {
            var page = JsonSerializer.Deserialize<SurveyThankYouDto>(json, Options);
            return page is not null && IsValid(page) ? page : Default;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return Default;
        }
    }

    /// <summary>The page as stored.</summary>
    public static string Serialize(SurveyThankYouDto page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return JsonSerializer.Serialize(page, Options);
    }

    private static bool IsValid(SurveyThankYouDto page)
    {
        return !string.IsNullOrWhiteSpace(page.Heading) && page.Message is not null && Pictures.Contains(page.Picture)
            && page.Translations is not null && page.Translations.Values.All(t => t is not null && !string.IsNullOrWhiteSpace(t.Heading));
    }
}
