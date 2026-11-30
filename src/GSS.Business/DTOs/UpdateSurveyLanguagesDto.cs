namespace GSS.Business.DTOs;

/// <summary>
/// A survey's whole language settings. Switching multi-language off clears the primary language and the translations,
/// the thank-you page's included.
/// </summary>
public sealed record UpdateSurveyLanguagesDto
{
    /// <summary>True to translate the survey (required).</summary>
    public bool? EnableMultiLanguage { get; init; }

    /// <summary>Primary language: one of the lookup's languages (required when on).</summary>
    public int? PrimaryLanguageId { get; init; }

    /// <summary>Every translation by language code; only <c>gu</c> is supported (required when on, may be empty).</summary>
    public IReadOnlyDictionary<string, SurveyTranslationDto>? Translations { get; init; }

    /// <summary>
    /// The thank-you page's heading and message by language code; only <c>gu</c> is supported. Omitted or null keeps the
    /// current ones; an empty object removes them.
    /// </summary>
    public IReadOnlyDictionary<string, SurveyThankYouTranslationDto>? ThankYouTranslations { get; init; }
}
