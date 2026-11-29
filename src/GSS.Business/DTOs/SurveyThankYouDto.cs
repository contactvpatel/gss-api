namespace GSS.Business.DTOs;

/// <summary>
/// The page a person sees after submitting a survey.
/// </summary>
public sealed record SurveyThankYouDto
{
    /// <summary>Heading (required, at most 120 characters).</summary>
    public string Heading { get; init; } = string.Empty;

    /// <summary>Message under the heading (at most 1000 characters); line breaks are kept.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Picture above the heading: none, check or header.</summary>
    public string Picture { get; init; } = string.Empty;

    /// <summary>True to show a Close button.</summary>
    public bool ShowClose { get; init; }

    /// <summary>The heading and message by language code, e.g. <c>gu</c>.</summary>
    public IReadOnlyDictionary<string, SurveyThankYouTranslationDto> Translations { get; init; } =
        new Dictionary<string, SurveyThankYouTranslationDto>();
}
