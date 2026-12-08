using FluentValidation;
using GSS.Api.Models;
using GSS.Business.Validators;

namespace GSS.Api.Validators;

/// <summary>Validates <see cref="SurveyExportQuery"/>: a format of xlsx or csv.</summary>
public class SurveyExportQueryValidator : AbstractValidator<SurveyExportQuery>
{
    /// <summary>Defines the rules.</summary>
    public SurveyExportQueryValidator()
    {
        RuleFor(q => q.Format).Must(CreateSurveyExportDtoValidator.IsFormat).WithMessage(CreateSurveyExportDtoValidator.FormatMessage);
    }
}
