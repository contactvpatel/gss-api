using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyScheduleDto"/>.
/// </summary>
public class SaveSurveyScheduleDtoValidator : AbstractValidator<SaveSurveyScheduleDto>
{
    /// <summary>The earliest start date.</summary>
    public static readonly DateOnly EarliestStart = new(1900, 1, 1);

    /// <summary>Defines the rules.</summary>
    public SaveSurveyScheduleDtoValidator()
    {
        RuleFor(x => x.GeoLevelId)
            .GreaterThan(0)
            .WithMessage("Geo level is required.");

        RuleFor(x => x.StartDate)
            .NotEmpty()
            .WithMessage("Start date is required.");

        RuleFor(x => x.EndDate)
            .NotEmpty()
            .WithMessage("End date is required.");

        // A year typed short (0026 for 2026) is a valid date that would schedule centuries.
        RuleFor(x => x.StartDate)
            .GreaterThanOrEqualTo(EarliestStart)
            .WithMessage("Start date must be 1900-01-01 or later.")
            .When(x => x.StartDate != default);

        RuleFor(x => x.StartDate)
            .LessThan(x => x.EndDate)
            .WithMessage("Start date must be before end date.")
            .When(x => x.StartDate != default && x.EndDate != default);

        RuleFor(x => x.SurveyFrequencyTypeId)
            .GreaterThan(0)
            .WithMessage("Frequency is required.");
    }
}
