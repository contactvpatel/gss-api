using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates the thank-you page's translations: supported languages only, each with a heading and a message of bounded
/// length.
/// </summary>
public class SurveyThankYouTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, SurveyThankYouTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public SurveyThankYouTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => SurveyTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Only these translation languages are supported: {string.Join(", ", SurveyTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Heading) && t.Message is not null)
            .WithMessage("A thank-you translation needs a heading and a message.")
            .Must(t => t?.Heading is null || t.Heading.Length <= SurveyThankYou.HeadingMaxLength)
            .WithMessage($"Translated thank-you heading must be at most {SurveyThankYou.HeadingMaxLength} characters.")
            .Must(t => t?.Message is null || t.Message.Length <= SurveyThankYou.MessageMaxLength)
            .WithMessage($"Translated thank-you message must be at most {SurveyThankYou.MessageMaxLength} characters.");
    }
}
