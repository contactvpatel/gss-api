using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateQuestionDto"/>. Lengths match the <c>dbo.Question</c> columns.
/// </summary>
public class CreateQuestionDtoValidator : AbstractValidator<CreateQuestionDto>
{
    /// <summary>Longest question text (the column's size).</summary>
    public const int NameMaxLength = 512;

    /// <summary>Defines the rules.</summary>
    public CreateQuestionDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Question is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Question must be at most {NameMaxLength} characters.");

        RuleFor(x => x.QuestionTypeId)
            .GreaterThan(0)
            .WithMessage("Question Type is required.");

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department is required.");

        RuleFor(x => x.Translations)
            .SetValidator(new QuestionTranslationsValidator()!)
            .When(x => x.Translations != null);

        RuleFor(x => x.Settings)
            .SetValidator(new QuestionSettingsValidator()!)
            .When(x => x.Settings != null);
    }
}
