using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyScheduleDto"/>.
/// </summary>
public class SaveSurveyScheduleDtoValidator : AbstractValidator<SaveSurveyScheduleDto>
{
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

        RuleFor(x => x.StartDate)
            .LessThan(x => x.EndDate)
            .WithMessage("Start date must be before end date.")
            .When(x => x.StartDate != default && x.EndDate != default);

        RuleFor(x => x.SurveyFrequencyTypeId)
            .GreaterThan(0)
            .WithMessage("Frequency is required.");
    }
}
