using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateRegularExpressionDto"/>: the create rules for each field that is present.
/// </summary>
public class UpdateRegularExpressionDtoValidator : AbstractValidator<UpdateRegularExpressionDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateRegularExpressionDtoValidator()
    {
        // Null leaves the value unchanged; blank is rejected, as on create.
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name cannot be empty or whitespace if provided.")
            .MaximumLength(CreateRegularExpressionDtoValidator.NameMaxLength)
            .WithMessage($"Name must be at most {CreateRegularExpressionDtoValidator.NameMaxLength} characters.")
            .When(x => x.Name != null);

        RuleFor(x => x.Description)
            .MaximumLength(CreateRegularExpressionDtoValidator.DescriptionMaxLength)
            .WithMessage($"Description must be at most {CreateRegularExpressionDtoValidator.DescriptionMaxLength} characters.")
            .When(x => x.Description != null);

        RuleFor(x => x.Pattern)
            .NotEmpty()
            .WithMessage("Pattern cannot be empty or whitespace if provided.")
            .MaximumLength(CreateRegularExpressionDtoValidator.PatternMaxLength)
            .WithMessage($"Pattern must be at most {CreateRegularExpressionDtoValidator.PatternMaxLength} characters.")
            .Must(CreateRegularExpressionDtoValidator.IsValidPattern)
            .WithMessage("Pattern is not a valid regular expression.")
            .When(x => x.Pattern != null);

        RuleFor(x => x.ValidationMessage)
            .NotEmpty()
            .WithMessage("Validation message cannot be empty or whitespace if provided.")
            .MaximumLength(CreateRegularExpressionDtoValidator.ValidationMessageMaxLength)
            .WithMessage($"Validation message must be at most {CreateRegularExpressionDtoValidator.ValidationMessageMaxLength} characters.")
            .When(x => x.ValidationMessage != null);

        RuleFor(x => x.Translations)
            .SetValidator(new RegularExpressionTranslationsValidator()!)
            .When(x => x.Translations != null);
    }
}
