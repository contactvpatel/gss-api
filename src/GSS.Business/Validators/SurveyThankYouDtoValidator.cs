using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a survey's thank-you page: a heading, a message of bounded length, a known picture, and a heading per
/// supported translation language.
/// </summary>
public class SurveyThankYouDtoValidator : AbstractValidator<SurveyThankYouDto>
{
    /// <summary>Defines the rules.</summary>
    public SurveyThankYouDtoValidator()
    {
        RuleFor(x => x.Heading)
            .Must(h => !string.IsNullOrWhiteSpace(h))
            .WithMessage("Thank-you heading is required.")
            .MaximumLength(SurveyThankYou.HeadingMaxLength)
            .WithMessage($"Thank-you heading must be at most {SurveyThankYou.HeadingMaxLength} characters.");

        RuleFor(x => x.Message)
            .NotNull()
            .WithMessage("Thank-you message is required; send an empty text for none.")
            .MaximumLength(SurveyThankYou.MessageMaxLength)
            .WithMessage($"Thank-you message must be at most {SurveyThankYou.MessageMaxLength} characters.");

        RuleFor(x => x.Picture)
            .Must(p => SurveyThankYou.Pictures.Contains(p))
            .WithMessage($"Thank-you picture must be one of: {string.Join(", ", SurveyThankYou.Pictures)}.");

        RuleFor(x => x.Translations)
            .NotNull()
            .WithMessage("Translations is required; send an empty object for none.");

        RuleFor(x => x.Translations.Keys)
            .Must(keys => keys.All(k => SurveyTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Only these translation languages are supported: {string.Join(", ", SurveyTranslations.SupportedLanguages)}.")
            .When(x => x.Translations is not null);

        RuleForEach(x => x.Translations.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Heading) && t.Message is not null)
            .WithMessage("A translation needs a heading and a message.")
            .Must(t => t?.Heading is null || t.Heading.Length <= SurveyThankYou.HeadingMaxLength)
            .WithMessage($"Translated heading must be at most {SurveyThankYou.HeadingMaxLength} characters.")
            .Must(t => t?.Message is null || t.Message.Length <= SurveyThankYou.MessageMaxLength)
            .WithMessage($"Translated message must be at most {SurveyThankYou.MessageMaxLength} characters.")
            .When(x => x.Translations is not null);
    }
}
