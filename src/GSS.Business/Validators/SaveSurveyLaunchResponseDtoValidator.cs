using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyLaunchResponseDto"/>: the shape of each answer. Whether the questions and options
/// belong to the survey is checked by the service, which knows the survey.
/// </summary>
public class SaveSurveyLaunchResponseDtoValidator : AbstractValidator<SaveSurveyLaunchResponseDto>
{
    /// <summary>Longest answer text.</summary>
    public const int ValueMaxLength = 10_000;

    /// <summary>Defines the rules.</summary>
    public SaveSurveyLaunchResponseDtoValidator()
    {
        RuleFor(x => x.Answers)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("Answers are required.")
            .Must(a => a.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"At most {BatchLimits.MaxBatchSize} answers can be saved at once.")
            .Must(a => a.Select(x => x?.QuestionId).Distinct().Count() == a.Count)
            .WithMessage("Each question can be answered once.");

        RuleForEach(x => x.Answers)
            .NotNull()
            .WithMessage("An answer cannot be null.");

        RuleForEach(x => x.Answers).ChildRules(answer =>
        {
            answer.RuleFor(a => a.QuestionId)
                .GreaterThan(0)
                .WithMessage("Question is required.");

            answer.RuleFor(a => a.ResponseId)
                .GreaterThan(0)
                .When(a => a.ResponseId is not null)
                .WithMessage("Option must be a positive ID.");

            answer.RuleFor(a => a.Value)
                .MaximumLength(ValueMaxLength)
                .WithMessage($"An answer must be at most {ValueMaxLength} characters.");
        });
    }
}
