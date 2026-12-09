using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateQuestionResponseDto"/>.
/// </summary>
public class CreateQuestionResponseDtoValidator : AbstractValidator<CreateQuestionResponseDto>
{
    /// <summary>Defines the rules.</summary>
    public CreateQuestionResponseDtoValidator()
    {
        RuleFor(x => x.QuestionId)
            .GreaterThan(0)
            .WithMessage("Question is required.");

        // A child validator skips a null value, so "responseIds": null needs its own rule.
        RuleFor(x => x.ResponseIds)
            .NotNull()
            .WithMessage("At least one Response is required.")
            .SetValidator(new ResponseIdsValidator());
    }
}
