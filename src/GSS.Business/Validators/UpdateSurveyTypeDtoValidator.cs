using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveyTypeDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateSurveyTypeDtoValidator : AbstractValidator<UpdateSurveyTypeDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSurveyTypeDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSurveyTypeDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateSurveyTypeDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.Description)
            .MaximumLength(CreateSurveyTypeDtoValidator.DescriptionMaxLength)
            .WithMessage($"Description must be at most {CreateSurveyTypeDtoValidator.DescriptionMaxLength} characters.")
            .When(x => x.Description != null);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .When(x => x.DepartmentId != null)
            .WithMessage("Department must be a valid ID.");
    }
}
