using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyDesignDto"/>: every override a known setting with a value the renderer understands,
/// and a complete thank-you page. Whether the theme can be used, and its locks, are checked by the service.
/// </summary>
public class SaveSurveyDesignDtoValidator : AbstractValidator<SaveSurveyDesignDto>
{
    /// <summary>Defines the rules.</summary>
    public SaveSurveyDesignDtoValidator()
    {
        RuleFor(x => x.SurveyThemeId)
            .GreaterThan(0)
            .WithMessage("Theme must be a valid ID.")
            .When(x => x.SurveyThemeId is not null);

        RuleFor(x => x.Overrides)
            .NotNull()
            .WithMessage("Overrides is required; send an empty object for none.");

        RuleFor(x => x.Overrides!)
            .Custom((overrides, context) =>
            {
                foreach (var (path, value) in overrides)
                {
                    if (SurveyThemeTokens.Check(path, value) is { } error)
                    {
                        context.AddFailure($"Overrides.{path}", error);
                    }
                }
            })
            .When(x => x.Overrides is not null);

        RuleFor(x => x.ThankYou)
            .NotNull()
            .WithMessage("Thank-you page is required.");

        RuleFor(x => x.ThankYou!)
            .SetValidator(new SaveSurveyThankYouDtoValidator())
            .When(x => x.ThankYou is not null);
    }
}
