using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveyDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateSurveyDtoValidator : AbstractValidator<UpdateSurveyDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSurveyDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSurveyDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateSurveyDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.Description)
            .NotEmpty()
            .WithMessage("Description cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSurveyDtoValidator.DescriptionMaxLength)
            .WithMessage($"Description must be at most {CreateSurveyDtoValidator.DescriptionMaxLength} characters.")
            .When(x => x.Description != null);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department must be a valid ID.")
            .When(x => x.DepartmentId != null);

        RuleFor(x => x.SurveySubTypeId)
            .GreaterThan(0)
            .WithMessage("Survey sub-type must be a valid ID.")
            .When(x => x.SurveySubTypeId != null);

        RuleFor(x => x.SurveyAssignmentTypeId)
            .GreaterThan(0)
            .WithMessage("Assignment type must be a valid ID.")
            .When(x => x.SurveyAssignmentTypeId != null);

        RuleFor(x => x.SurveyAnonymousTypeId)
            .GreaterThan(0)
            .WithMessage("Anonymity must be a valid ID.")
            .When(x => x.SurveyAnonymousTypeId != null);
    }
}
