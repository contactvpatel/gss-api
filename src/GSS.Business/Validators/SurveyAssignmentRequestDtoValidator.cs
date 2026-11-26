using System.Text.RegularExpressions;
using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SurveyAssignmentRequestDto"/>. Whether the schedule offers the months is checked by the service.
/// </summary>
public partial class SurveyAssignmentRequestDtoValidator : AbstractValidator<SurveyAssignmentRequestDto>
{
    /// <summary>Defines the rules.</summary>
    public SurveyAssignmentRequestDtoValidator()
    {
        RuleFor(x => x.Periods)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Pick at least one period.")
            .Must(periods => periods.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"At most {BatchLimits.MaxBatchSize} periods.")
            .Must(periods => periods.All(p => p is not null && Month().IsMatch(p)))
            .WithMessage("Periods must be months written yyyy-MM.")
            .Must(periods => periods.Distinct(StringComparer.Ordinal).Count() == periods.Count)
            .WithMessage("Periods must be distinct.");
    }

    [GeneratedRegex(@"^[0-9]{4}-(0[1-9]|1[0-2])\z")]
    private static partial Regex Month();
}
