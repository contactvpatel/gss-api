using FluentValidation;
using GSS.Business.DTOs;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveyShareLinkDto"/>. A field left out is not checked; the service checks the dates
/// against the stored ones.
/// </summary>
public class UpdateSurveyShareLinkDtoValidator : AbstractValidator<UpdateSurveyShareLinkDto>
{
    /// <summary>Defines the rules.</summary>
    public UpdateSurveyShareLinkDtoValidator()
    {
        RuleFor(x => x.Label)
            .NotEmpty()
            .WithMessage("Label can't be blank.")
            .MaximumLength(CreateSurveyShareLinkDtoValidator.LabelMaxLength)
            .WithMessage($"Label must be at most {CreateSurveyShareLinkDtoValidator.LabelMaxLength} characters.")
            .When(x => x.Label is not null);

        RuleFor(x => x.MaxResponses)
            .GreaterThanOrEqualTo(1)
            .When(x => x.MaxResponses.HasValue)
            .WithMessage("Max responses must be at least 1.");

        RuleFor(x => x.ClosesAt)
            .GreaterThan(x => x.OpensAt)
            .When(x => x.OpensAt.HasValue && x.ClosesAt.HasValue)
            .WithMessage("Closes at must be later than opens at.");
    }
}
