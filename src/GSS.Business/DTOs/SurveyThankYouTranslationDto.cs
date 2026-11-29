namespace GSS.Business.DTOs;

/// <summary>
/// The thank-you page's text in one language.
/// </summary>
public sealed record SurveyThankYouTranslationDto
{
    /// <summary>Heading in the language (required, at most 120 characters).</summary>
    public string Heading { get; init; } = string.Empty;

    /// <summary>Message in the language (at most 1000 characters).</summary>
    public string Message { get; init; } = string.Empty;
}
