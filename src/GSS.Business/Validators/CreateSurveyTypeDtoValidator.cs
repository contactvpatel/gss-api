using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateSurveyTypeDto"/>. Lengths match the <c>dbo.SurveyType</c> columns.
/// </summary>
public class CreateSurveyTypeDtoValidator : AbstractValidator<CreateSurveyTypeDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 250;

    /// <summary>Longest description (the column's size).</summary>
    public const int DescriptionMaxLength = 250;

    /// <summary>Defines the rules.</summary>
    public CreateSurveyTypeDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Name must be at most {NameMaxLength} characters.");

        RuleFor(x => x.Description)
            .MaximumLength(DescriptionMaxLength)
            .WithMessage($"Description must be at most {DescriptionMaxLength} characters.");

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department is required.");
    }
}
