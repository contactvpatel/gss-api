using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveySubTypeDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateSurveySubTypeDtoValidator : AbstractValidator<UpdateSurveySubTypeDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSurveySubTypeDtoValidator()
    {
        RuleFor(x => x.SurveyTypeId)
            .GreaterThan(0)
            .When(x => x.SurveyTypeId != null)
            .WithMessage("Survey type must be a valid ID.");

        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSurveySubTypeDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateSurveySubTypeDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.Description)
            .NotEmpty()
            .WithMessage("Description cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSurveySubTypeDtoValidator.DescriptionMaxLength)
            .WithMessage($"Description must be at most {CreateSurveySubTypeDtoValidator.DescriptionMaxLength} characters.")
            .When(x => x.Description != null);
    }
}
