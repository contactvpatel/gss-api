using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateResponseDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateResponseDtoValidator : AbstractValidator<UpdateResponseDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateResponseDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateResponseDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateResponseDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .When(x => x.DepartmentId != null)
            .WithMessage("Department must be a valid ID.");

        RuleFor(x => x.Translations)
            .SetValidator(new ResponseTranslationsValidator()!)
            .When(x => x.Translations != null);
    }
}
