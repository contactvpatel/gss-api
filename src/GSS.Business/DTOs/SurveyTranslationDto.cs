namespace GSS.Business.DTOs;

/// <summary>
/// A survey's text in one language.
/// </summary>
public sealed record SurveyTranslationDto
{
    /// <summary>Survey name in the language (required, at most 250 characters).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Survey description in the language (required, at most 512 characters).</summary>
    public string Description { get; init; } = string.Empty;
}
