using System.Text.Json;

namespace GSS.Business.DTOs;

/// <summary>
/// One saved state of a survey's design, whole: what the Design step needs to show it again and save it as the design.
/// </summary>
public sealed record SurveyDesignVersionDto
{
    /// <summary>The version's ID.</summary>
    public int SurveyDesignVersionId { get; init; }

    /// <summary>When it was saved (UTC).</summary>
    public DateTime Saved { get; init; }

    /// <summary>The theme it was based on, as it is now with every setting; the GSS default theme when that was deleted since.</summary>
    public SurveyThemeDto Theme { get; init; } = new();

    /// <summary>The settings it changed from its theme, by setting name.</summary>
    public IReadOnlyDictionary<string, JsonElement> Overrides { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>The thank-you page, without translations: the Languages step sets those.</summary>
    public SaveSurveyThankYouDto ThankYou { get; init; } = new();
}
