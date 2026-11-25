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

        RuleFor(x => x.ResponseIds)
            .SetValidator(new ResponseIdsValidator());
    }
}
