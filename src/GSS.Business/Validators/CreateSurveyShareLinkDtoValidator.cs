using FluentValidation;
using GSS.Business.DTOs;
using GSS.Core.Entities;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="CreateSurveyShareLinkDto"/>. The label length matches the <c>dbo.SurveyShareLink</c> column.
/// </summary>
public class CreateSurveyShareLinkDtoValidator : AbstractValidator<CreateSurveyShareLinkDto>
{
    /// <summary>Longest label (the column's size).</summary>
    public const int LabelMaxLength = 100;

    /// <summary>Defines the rules.</summary>
    public CreateSurveyShareLinkDtoValidator()
    {
        RuleFor(x => x.AccessMode)
            .Must(mode => mode is ShareLinkAccessModes.Sso or ShareLinkAccessModes.Public)
            .WithMessage($"Access mode must be {ShareLinkAccessModes.Sso} or {ShareLinkAccessModes.Public}.");

        RuleFor(x => x.Label)
            .NotEmpty()
            .WithMessage("Label is required.")
            .MaximumLength(LabelMaxLength)
            .WithMessage($"Label must be at most {LabelMaxLength} characters.");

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
