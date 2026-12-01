using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateLegacySurveyLaunchDto"/>.
/// </summary>
public class CreateLegacySurveyLaunchDtoValidator : AbstractValidator<CreateLegacySurveyLaunchDto>
{
    /// <summary>The query formats of the old survey URLs.</summary>
    public static readonly string[] Formats = ["plain", "encrypted"];

    /// <summary>Defines the rules.</summary>
    public CreateLegacySurveyLaunchDtoValidator()
    {
        RuleFor(x => x.SurveyId)
            .GreaterThan(0)
            .WithMessage("Survey is required.");

        RuleFor(x => x.Format)
            .Must(f => Formats.Contains(f))
            .WithMessage("Format must be plain or encrypted.");

        RuleFor(x => x.Query)
            .NotNull()
            .WithMessage("Query is required.")
            .MaximumLength(LegacySurveyQuery.MaxLength)
            .WithMessage($"Query must be at most {LegacySurveyQuery.MaxLength} characters.");

        RuleFor(x => x.Query)
            .NotEmpty()
            .When(x => x.Format == "encrypted")
            .WithMessage("An encrypted link needs its query.");
    }
}
