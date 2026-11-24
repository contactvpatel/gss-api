using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateSurveySubTypeDto"/>. Lengths match the <c>dbo.SurveySubType</c> columns.
/// </summary>
public class CreateSurveySubTypeDtoValidator : AbstractValidator<CreateSurveySubTypeDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 200;

    /// <summary>Longest description (the column's size).</summary>
    public const int DescriptionMaxLength = 500;

    /// <summary>Defines the rules.</summary>
    public CreateSurveySubTypeDtoValidator()
    {
        RuleFor(x => x.SurveyTypeId)
            .GreaterThan(0)
            .WithMessage("Survey type is required.");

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
    }
}
