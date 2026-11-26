using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CloneSurveyDto"/>: the name rules of survey create.
/// </summary>
public class CloneSurveyDtoValidator : AbstractValidator<CloneSurveyDto>
{
    /// <summary>Defines the rules.</summary>
    public CloneSurveyDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(CreateSurveyDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateSurveyDtoValidator.NameMaxLength} characters.");
    }
}
