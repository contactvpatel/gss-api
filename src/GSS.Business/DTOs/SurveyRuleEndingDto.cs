namespace GSS.Business.DTOs;

/// <summary>
/// The page shown when a rule ends the survey, in place of the survey's thank-you page. Its picture and close button
/// are the thank-you page's.
/// </summary>
public sealed record SurveyRuleEndingDto
{
    /// <summary>Heading (required, at most 120 characters).</summary>
    public string Heading { get; init; } = string.Empty;

    /// <summary>Message (at most 1000 characters; may be empty).</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>The heading and message in other languages, by language code (gu).</summary>
    public IReadOnlyDictionary<string, SurveyThankYouTranslationDto> Translations { get; init; } =
        new Dictionary<string, SurveyThankYouTranslationDto>();
}
