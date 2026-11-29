using System.Text.Json;

namespace GSS.Business.DTOs;

/// <summary>
/// How a survey looks: its theme, the settings it changes, and its thank-you page.
/// </summary>
public sealed record SurveyDesignDto
{
    /// <summary>False until the survey's design is first saved; until then it uses the GSS default theme.</summary>
    public bool IsSaved { get; init; }

    /// <summary>The theme the design is based on.</summary>
    public SurveyThemeDto Theme { get; init; } = new();

    /// <summary>The settings the survey changes from its theme, by setting name.</summary>
    public IReadOnlyDictionary<string, JsonElement> Overrides { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>The thank-you page.</summary>
    public SurveyThankYouDto ThankYou { get; init; } = new();
}
