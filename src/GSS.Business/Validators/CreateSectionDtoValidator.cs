using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateSectionDto"/>. Lengths match the <c>dbo.Section</c> columns.
/// </summary>
public class CreateSectionDtoValidator : AbstractValidator<CreateSectionDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 250;

    /// <summary>Longest description (the column's size).</summary>
    public const int DescriptionMaxLength = 1000;

    /// <summary>Defines the rules.</summary>
    public CreateSectionDtoValidator()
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

        RuleFor(x => x.Translations)
            .SetValidator(new SectionTranslationsValidator()!)
            .When(x => x.Translations != null);
    }
}
