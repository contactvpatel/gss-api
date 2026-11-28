using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates the shape of a <see cref="SurveyLayoutDto"/>: rows of one to <see cref="MaxQuestionsPerRow"/> questions. Whether the layout matches the
/// survey is checked when it is saved.
/// </summary>
public class SurveyLayoutDtoValidator : AbstractValidator<SurveyLayoutDto>
{
    /// <summary>Most questions shown side by side.</summary>
    public const int MaxQuestionsPerRow = SurveyLayout.MaxQuestionsPerRow;

    /// <summary>Defines the rules.</summary>
    public SurveyLayoutDtoValidator()
    {
        RuleFor(x => x.Rows)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("Rows is required.")
            .Must(rows => rows.All(row => row is not null))
            .WithMessage("Rows cannot contain null.");

        RuleForEach(x => x.Rows)
            .ChildRules(row =>
            {
                row.RuleFor(r => r.SurveyTemplateIds)
                    .Cascade(CascadeMode.Stop)
                    .NotNull()
                    .WithMessage("A row needs its questions.")
                    .Must(ids => ids.Count is >= 1 and <= MaxQuestionsPerRow)
                    .WithMessage($"A row holds one to {MaxQuestionsPerRow} questions.")
                    .Must(ids => ids.All(id => id > 0))
                    .WithMessage("Survey question IDs must be positive.");

                row.RuleFor(r => r.SectionId)
                    .GreaterThan(0)
                    .WithMessage("Section must be a valid ID.")
                    .When(r => r.SectionId != null);
            });
    }
}
