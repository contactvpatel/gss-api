using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="AddSurveyQuestionsDto"/>.
/// </summary>
public class AddSurveyQuestionsDtoValidator : AbstractValidator<AddSurveyQuestionsDto>
{
    /// <summary>Defines the rules.</summary>
    public AddSurveyQuestionsDtoValidator()
    {
        RuleFor(x => x.QuestionIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("At least one question is required.")
            .Must(ids => ids.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"At most {BatchLimits.MaxBatchSize} questions can be added at once.")
            .Must(ids => ids.All(id => id > 0))
            .WithMessage("Question IDs must be positive.")
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("A question can be added only once.");

        RuleFor(x => x.SectionId)
            .GreaterThan(0)
            .WithMessage("Section must be a valid ID.")
            .When(x => x.SectionId != null);
    }
}
