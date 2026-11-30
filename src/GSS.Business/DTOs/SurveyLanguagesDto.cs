namespace GSS.Business.DTOs;

/// <summary>
/// A survey's language settings.
/// </summary>
public sealed record SurveyLanguagesDto
{
    /// <summary>True when the survey is translated.</summary>
    public bool EnableMultiLanguage { get; init; }

    /// <summary>Primary language code; null when multi-language was never on or is off.</summary>
    public int? PrimaryLanguageId { get; init; }

    /// <summary>The language the survey opens in: en, or gu when Gujarati is its primary language. Read only.</summary>
    public string PrimaryLanguage { get; init; } = "en";

    /// <summary>Translations by language code, e.g. <c>gu</c>.</summary>
    public IReadOnlyDictionary<string, SurveyTranslationDto> Translations { get; init; } =
        new Dictionary<string, SurveyTranslationDto>();

    /// <summary>The thank-you page's heading and message by language code, e.g. <c>gu</c>.</summary>
    public IReadOnlyDictionary<string, SurveyThankYouTranslationDto> ThankYouTranslations { get; init; } =
        new Dictionary<string, SurveyThankYouTranslationDto>();
}
