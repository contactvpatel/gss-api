using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateQuestionDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateQuestionDtoValidator : AbstractValidator<UpdateQuestionDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateQuestionDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Question cannot be empty or whitespace if provided.")
            .MaximumLength(CreateQuestionDtoValidator.NameMaxLength)
            .WithMessage($"Question must be at most {CreateQuestionDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.QuestionTypeId)
            .GreaterThan(0)
            .When(x => x.QuestionTypeId != null)
            .WithMessage("Question Type must be a valid ID.");

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .When(x => x.DepartmentId != null)
            .WithMessage("Department must be a valid ID.");

        RuleFor(x => x.Translations)
            .SetValidator(new QuestionTranslationsValidator()!)
            .When(x => x.Translations != null);

        RuleFor(x => x.Settings)
            .SetValidator(new QuestionSettingsValidator()!)
            .When(x => x.Settings != null);
    }
}
