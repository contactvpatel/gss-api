using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateSurveyDto"/>. Lengths match the <c>dbo.Survey</c> columns.
/// </summary>
public class CreateSurveyDtoValidator : AbstractValidator<CreateSurveyDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 250;

    /// <summary>Longest description (the column's size).</summary>
    public const int DescriptionMaxLength = 512;

    /// <summary>Defines the rules.</summary>
    public CreateSurveyDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Name must be at most {NameMaxLength} characters.");

        RuleFor(x => x.Description)
            .NotEmpty()
            .WithMessage("Description is required.")
            .MaximumLength(DescriptionMaxLength)
            .WithMessage($"Description must be at most {DescriptionMaxLength} characters.");

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department is required.");

        RuleFor(x => x.SurveySubTypeId)
            .GreaterThan(0)
            .WithMessage("Survey sub-type is required.");

        RuleFor(x => x.SurveyAssignmentTypeId)
            .GreaterThan(0)
            .WithMessage("Assignment type is required.");

        RuleFor(x => x.SurveyAnonymousTypeId)
            .GreaterThan(0)
            .WithMessage("Anonymity is required.");
    }
}
