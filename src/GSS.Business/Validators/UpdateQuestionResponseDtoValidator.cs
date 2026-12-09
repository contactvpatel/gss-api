using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateQuestionResponseDto"/>.
/// </summary>
public class UpdateQuestionResponseDtoValidator : AbstractValidator<UpdateQuestionResponseDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateQuestionResponseDtoValidator()
    {
        // A child validator skips a null value, so "responseIds": null needs its own rule.
        RuleFor(x => x.ResponseIds)
            .NotNull()
            .WithMessage("At least one Response is required.")
            .SetValidator(new ResponseIdsValidator());
    }
}
