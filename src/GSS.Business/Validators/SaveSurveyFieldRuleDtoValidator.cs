using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates <see cref="SaveSurveyFieldRuleDto"/>. Lengths match the <c>dbo.SurveyFieldRule</c> and
/// <c>dbo.SurveyFieldRuleCondition</c> columns. A rule needs an action, a branch or an effect; without <c>branches</c> or
/// <c>effects</c> (the stored ones are kept) it needs one of the others here, and the service checks the stored rows.
/// </summary>
public class SaveSurveyFieldRuleDtoValidator : AbstractValidator<SaveSurveyFieldRuleDto>
{
    /// <summary>Longest name (the column's size).</summary>
    public const int NameMaxLength = 50;

    /// <summary>Longest response value (the column's size).</summary>
    public const int ResponseValueMaxLength = 500;

    /// <summary>The longest value an effect sets (<c>SurveyFieldRuleEffect.Value</c>).</summary>
    public const int EffectValueMaxLength = 500;

    /// <summary>Defines the rules.</summary>
    public SaveSurveyFieldRuleDtoValidator()
    {
        RuleFor(x => x.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("Name is required.")
            .MaximumLength(NameMaxLength)
            .WithMessage($"Name must be at most {NameMaxLength} characters.")
            .Must(VarcharText.IsStorable)
            .WithMessage("Name can use only English and Western European characters.");

        RuleFor(x => x.LogicalOperatorId)
            .GreaterThan(0)
            .WithMessage("Logical operator is required.");

        RuleFor(x => x.Conditions)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("At least one condition is required.")
            .Must(rows => rows.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"A rule can have at most {BatchLimits.MaxBatchSize} conditions.")
            .Must(rows => rows.All(row => row is not null))
            .WithMessage("Conditions cannot contain null.");

        RuleFor(x => x.Actions)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithMessage("Actions are required.")
            .Must((rule, rows) => rows.Count > 0 || rule.Branches is { Count: > 0 } || rule.Effects is { Count: > 0 })
            .WithMessage("At least one action is required.")
            .Must(rows => rows.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"A rule can have at most {BatchLimits.MaxBatchSize} actions.")
            .Must(rows => rows.All(row => row is not null))
            .WithMessage("Actions cannot contain null.");

        RuleFor(x => x.Branches)
            .Cascade(CascadeMode.Stop)
            .Must(rows => rows!.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"A rule can have at most {BatchLimits.MaxBatchSize} branches.")
            .Must(rows => rows!.All(row => row is not null))
            .WithMessage("Branches cannot contain null.")
            .When(x => x.Branches is not null);

        RuleForEach(x => x.Branches)
            .ChildRules(row =>
            {
                row.RuleFor(b => b.Type)
                    .Must(type => SurveyRuleBranchTypes.All.Contains(type, StringComparer.Ordinal))
                    .WithMessage($"Branch type must be one of: {string.Join(", ", SurveyRuleBranchTypes.All)}.");

                row.RuleFor(b => b.SectionId)
                    .Cascade(CascadeMode.Stop)
                    .NotNull()
                    .WithMessage("Section is required.")
                    .GreaterThan(0)
                    .WithMessage("Section must be a valid ID.")
                    .When(b => b.Type != SurveyRuleBranchTypes.EndSurvey);

                row.RuleFor(b => b.SectionId)
                    .Null()
                    .WithMessage("Ending the survey takes no section.")
                    .When(b => b.Type == SurveyRuleBranchTypes.EndSurvey);

                row.RuleFor(b => b.Ending)
                    .Null()
                    .WithMessage("Only ending the survey takes an ending page.")
                    .When(b => b.Type != SurveyRuleBranchTypes.EndSurvey);

                row.RuleFor(b => b.Ending!)
                    .SetValidator(new SurveyRuleEndingValidator())
                    .When(b => b.Ending is not null);
            })
            .When(x => x.Branches is not null && x.Branches.All(row => row is not null));

        RuleFor(x => x.Effects)
            .Cascade(CascadeMode.Stop)
            .Must(rows => rows!.Count <= BatchLimits.MaxBatchSize)
            .WithMessage($"A rule can have at most {BatchLimits.MaxBatchSize} effects.")
            .Must(rows => rows!.All(row => row is not null))
            .WithMessage("Effects cannot contain null.")
            .When(x => x.Effects is not null);

        RuleForEach(x => x.Effects)
            .ChildRules(row =>
            {
                row.RuleFor(e => e.Type)
                    .Must(type => SurveyRuleEffectTypes.All.Contains(type, StringComparer.Ordinal))
                    .WithMessage($"Effect type must be one of: {string.Join(", ", SurveyRuleEffectTypes.All)}.");

                row.RuleFor(e => e.QuestionId)
                    .GreaterThan(0)
                    .WithMessage("Question is required.");

                row.RuleFor(e => e.ResponseId)
                    .GreaterThan(0)
                    .WithMessage("Response must be a valid ID.")
                    .When(e => e.ResponseId != null);

                row.RuleFor(e => e.Value)
                    .MaximumLength(EffectValueMaxLength)
                    .WithMessage($"Value must be at most {EffectValueMaxLength} characters.");

                row.RuleFor(e => e)
                    .Must(e => e.ResponseId is not null == string.IsNullOrWhiteSpace(e.Value))
                    .WithMessage("Setting a value takes either a response or a value.")
                    .When(e => e.Type == SurveyRuleEffectTypes.SetValue);

                row.RuleFor(e => e)
                    .Must(e => e.ResponseId is null && e.Value is null)
                    .WithMessage("Only setting a value takes a response or a value.")
                    .When(e => e.Type != SurveyRuleEffectTypes.SetValue);
            })
            .When(x => x.Effects is not null && x.Effects.All(row => row is not null));

        RuleForEach(x => x.Conditions)
            .ChildRules(row =>
            {
                row.RuleFor(c => c.QuestionId)
                    .GreaterThan(0)
                    .WithMessage("Question is required.");

                row.RuleFor(c => c.ComparisonOperatorId)
                    .GreaterThan(0)
                    .WithMessage("Comparison operator is required.");

                row.RuleFor(c => c.ResponseId)
                    .GreaterThan(0)
                    .WithMessage("Response must be a valid ID.")
                    .When(c => c.ResponseId != null);

                row.RuleFor(c => c.ResponseValue)
                    .MaximumLength(ResponseValueMaxLength)
                    .WithMessage($"Response value must be at most {ResponseValueMaxLength} characters.")
                    .Must(VarcharText.IsStorable)
                    .WithMessage("Response value can use only English and Western European characters.");
            });

        RuleForEach(x => x.Actions)
            .ChildRules(row =>
            {
                row.RuleFor(a => a.QuestionId)
                    .GreaterThan(0)
                    .WithMessage("Question is required.");

                row.RuleFor(a => a.ActionId)
                    .GreaterThan(0)
                    .WithMessage("Action is required.");
            });
    }
}
