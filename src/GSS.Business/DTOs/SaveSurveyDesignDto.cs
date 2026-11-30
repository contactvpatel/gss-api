using System.Text.Json;

namespace GSS.Business.DTOs;

/// <summary>
/// A survey's whole design, as saved from the Design step.
/// </summary>
public sealed record SaveSurveyDesignDto
{
    /// <summary>The theme to base the design on; null for the GSS default theme.</summary>
    public int? SurveyThemeId { get; init; }

    /// <summary>The settings to change from the theme, by setting name (required; send an empty object for none).</summary>
    public IReadOnlyDictionary<string, JsonElement>? Overrides { get; init; }

    /// <summary>The thank-you page (required). Its translations are kept: the Languages step sets them.</summary>
    public SaveSurveyThankYouDto? ThankYou { get; init; }
}
