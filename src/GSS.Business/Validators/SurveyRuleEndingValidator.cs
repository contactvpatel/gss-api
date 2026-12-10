using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SurveyRuleEndingDto"/> with the thank-you page's limits: a heading, a bounded message and
/// translations into supported languages only.
/// </summary>
public class SurveyRuleEndingValidator : AbstractValidator<SurveyRuleEndingDto>
{
    /// <summary>Defines the rules.</summary>
    public SurveyRuleEndingValidator()
    {
        RuleFor(x => x.Heading)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Ending heading is required.")
            .MaximumLength(SurveyThankYou.HeadingMaxLength)
            .WithMessage($"Ending heading must be at most {SurveyThankYou.HeadingMaxLength} characters.");

        RuleFor(x => x.Message)
            .MaximumLength(SurveyThankYou.MessageMaxLength)
            .WithMessage($"Ending message must be at most {SurveyThankYou.MessageMaxLength} characters.");

        RuleFor(x => x.Translations)
            .SetValidator(new SurveyThankYouTranslationsValidator())
            .When(x => x.Translations is not null);
    }
}
