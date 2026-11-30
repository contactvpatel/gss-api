using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a survey's thank-you page as the Design step saves it: a heading, a message of bounded length and a known
/// picture.
/// </summary>
public class SaveSurveyThankYouDtoValidator : AbstractValidator<SaveSurveyThankYouDto>
{
    /// <summary>Defines the rules.</summary>
    public SaveSurveyThankYouDtoValidator()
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
    }
}
