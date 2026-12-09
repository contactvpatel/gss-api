using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates the thank-you page's translations: supported languages only, each with a heading and a message of bounded
/// length (the message may be empty).
/// </summary>
public class SurveyThankYouTranslationsValidator() : TranslationsValidator<SurveyThankYouTranslationDto>(
    SurveyTranslations.SupportedLanguages,
    $"Only these translation languages are supported: {string.Join(", ", SurveyTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<SurveyThankYouTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.Heading)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translated thank-you heading is required.")
                .MaximumLength(SurveyThankYou.HeadingMaxLength)
                .WithMessage($"Translated thank-you heading must be at most {SurveyThankYou.HeadingMaxLength} characters.");

            RuleFor(t => t.Message)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("Translated thank-you message is required.")
                .MaximumLength(SurveyThankYou.MessageMaxLength)
                .WithMessage($"Translated thank-you message must be at most {SurveyThankYou.MessageMaxLength} characters.");
        }
    }
}
