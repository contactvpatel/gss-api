using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="UpdateSurveyQuestionDto"/>. Lengths match the <c>dbo.SurveyTemplate</c> and
/// <c>dbo.SurveyTemplateRegularExpression</c> columns.
/// </summary>
public class UpdateSurveyQuestionDtoValidator : AbstractValidator<UpdateSurveyQuestionDto>
{
    /// <summary>Longest remarks (the column's size).</summary>
    public const int RemarksMaxLength = 250;

    /// <summary>Longest validation message (the column's size).</summary>
    public const int ValidationMessageMaxLength = 500;

    /// <summary>Defines the rules.</summary>
    public UpdateSurveyQuestionDtoValidator()
    {
        // Both are required: a replace with an omitted field would otherwise reset it without being asked to.
        RuleFor(x => x.IsMandatory)
            .NotNull()
            .WithMessage("IsMandatory is required.");

        RuleFor(x => x.Remarks)
            .MaximumLength(RemarksMaxLength)
            .WithMessage($"Remarks must be at most {RemarksMaxLength} characters.")
            .Must(VarcharText.IsStorable)
            .WithMessage("Remarks can use only English and Western European characters.");

        RuleFor(x => x.Validations)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("Validations is required; send an empty list for none.")
            .Must(items => items!.All(item => item is not null))
            .WithMessage("Validations cannot contain null.")
            .Must(items => items!.Select(item => item.RegularExpressionId).Distinct().Count() == items!.Count)
            .WithMessage("A regular expression can be used only once.");

        RuleForEach(x => x.Validations)
            .ChildRules(item =>
            {
                item.RuleFor(v => v.RegularExpressionId)
                    .GreaterThan(0)
                    .WithMessage("Regular expression is required.");

                item.RuleFor(v => v.ValidationMessage)
                    .NotEmpty()
                    .WithMessage("Validation message is required.")
                    .MaximumLength(ValidationMessageMaxLength)
                    .WithMessage($"Validation message must be at most {ValidationMessageMaxLength} characters.");
            });
    }
}
