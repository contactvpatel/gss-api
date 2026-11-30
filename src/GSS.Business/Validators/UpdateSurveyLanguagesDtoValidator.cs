using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveyLanguagesDto"/>. Nothing but the switch matters when multi-language is off.
/// </summary>
public class UpdateSurveyLanguagesDtoValidator : AbstractValidator<UpdateSurveyLanguagesDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSurveyLanguagesDtoValidator()
    {
        RuleFor(x => x.EnableMultiLanguage)
            .NotNull()
            .WithMessage("EnableMultiLanguage is required.");

        When(x => x.EnableMultiLanguage == true, () =>
        {
            RuleFor(x => x.PrimaryLanguageId)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithMessage("Primary language is required.")
                .GreaterThan(0)
                .WithMessage("Primary language must be a valid ID.");

            // An omitted list would otherwise remove every translation without being asked to.
            RuleFor(x => x.Translations)
                .NotNull()
                .WithMessage("Translations is required; send an empty object for none.");

            RuleFor(x => x.Translations)
                .SetValidator(new SurveyTranslationsValidator()!)
                .When(x => x.Translations != null, ApplyConditionTo.CurrentValidator);

            RuleFor(x => x.ThankYouTranslations)
                .SetValidator(new SurveyThankYouTranslationsValidator()!)
                .When(x => x.ThankYouTranslations != null, ApplyConditionTo.CurrentValidator);
        });
    }
}
