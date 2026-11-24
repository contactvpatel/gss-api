using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateResponseDto"/>. Lengths match the <c>dbo.Response</c> columns.
/// </summary>
public class CreateResponseDtoValidator : AbstractValidator<CreateResponseDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 512;

    /// <summary>Defines the rules.</summary>
    public CreateResponseDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Name must be at most {NameMaxLength} characters.");

        RuleFor(x => x.DepartmentId)
            .GreaterThan(0)
            .WithMessage("Department is required.");

        RuleFor(x => x.Translations)
            .SetValidator(new ResponseTranslationsValidator()!)
            .When(x => x.Translations != null);
    }
}
