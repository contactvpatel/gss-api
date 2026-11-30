using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSectionDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateSectionDtoValidator : AbstractValidator<UpdateSectionDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSectionDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateSectionDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateSectionDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.Description)
            .MaximumLength(CreateSectionDtoValidator.DescriptionMaxLength)
            .WithMessage($"Description must be at most {CreateSectionDtoValidator.DescriptionMaxLength} characters.")
            .When(x => x.Description != null);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .When(x => x.DepartmentId != null)
            .WithMessage("Department must be a valid ID.");

        RuleFor(x => x.Translations)
            .SetValidator(new SectionTranslationsValidator()!)
            .When(x => x.Translations != null);
    }
}
