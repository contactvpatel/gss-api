using FluentValidation;
using GSS.Api.Models;

namespace GSS.Api.Validators;

/// <summary>Validates <see cref="SurveyResponsesQuery"/>: a page from 1 and a page size from 1 to 100.</summary>
public class SurveyResponsesQueryValidator : AbstractValidator<SurveyResponsesQuery>
{
    /// <summary>Defines the rules.</summary>
    public SurveyResponsesQueryValidator()
    {
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1).WithMessage("Page must be 1 or more.");
        RuleFor(q => q.PageSize)
            .InclusiveBetween(1, SurveyResponsesQuery.MaxPageSize)
            .WithMessage($"Page size must be between 1 and {SurveyResponsesQuery.MaxPageSize}.");
    }
}
