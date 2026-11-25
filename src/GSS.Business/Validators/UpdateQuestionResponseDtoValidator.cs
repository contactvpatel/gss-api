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
        RuleFor(x => x.ResponseIds)
            .SetValidator(new ResponseIdsValidator());
    }
}
