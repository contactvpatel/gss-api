using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>What saving a rule adds and removes. A requested row equal to a stored one is in neither list.</summary>
public sealed record SurveyFieldRuleChanges(
    IReadOnlyList<SurveyFieldRuleConditionInputDto> NewConditions,
    IReadOnlyList<SurveyFieldRuleActionInputDto> NewActions,
    IReadOnlyList<SurveyFieldRuleCondition> RemovedConditions,
    IReadOnlyList<SurveyFieldRuleAction> RemovedActions)
{
    /// <summary>Requested branches without a stored equal.</summary>
    public IReadOnlyList<SurveyFieldRuleBranchInputDto> NewBranches { get; init; } = [];

    /// <summary>Stored branches no requested branch equals.</summary>
    public IReadOnlyList<SurveyFieldRuleBranch> RemovedBranches { get; init; } = [];

    /// <summary>Requested effects without a stored equal.</summary>
    public IReadOnlyList<SurveyFieldRuleEffectInputDto> NewEffects { get; init; } = [];

    /// <summary>Stored effects no requested effect equals.</summary>
    public IReadOnlyList<SurveyFieldRuleEffect> RemovedEffects { get; init; } = [];

    /// <summary>True when the save adds or removes no row.</summary>
    public bool IsEmpty => NewConditions.Count == 0 && NewActions.Count == 0 && NewBranches.Count == 0 && NewEffects.Count == 0
        && RemovedConditions.Count == 0 && RemovedActions.Count == 0 && RemovedBranches.Count == 0 && RemovedEffects.Count == 0;
}

/// <summary>What new rule rows are checked against.</summary>
/// <param name="QuestionTypes">The questions on the survey only: question ID to type name.</param>
/// <param name="ResponseIds">Active response IDs of each question that has responses.</param>
/// <param name="Operators">Active comparison operators: code ID to name.</param>
/// <param name="ActionIds">Active action code IDs.</param>
/// <param name="Layout">The survey's questions by section, in order.</param>
public sealed record SurveyFieldRuleContext(
    IReadOnlyDictionary<int, string> QuestionTypes,
    IReadOnlyDictionary<int, IReadOnlySet<int>> ResponseIds,
    IReadOnlyDictionary<int, string> Operators,
    IReadOnlySet<int> ActionIds,
    SurveySectionLayout Layout)
{
    /// <summary>The settings of the survey's questions that have any, by question ID (decimal places of a set value).</summary>
    public IReadOnlyDictionary<int, QuestionSettingsDto?> Settings { get; init; } = new Dictionary<int, QuestionSettingsDto?>();
}

/// <summary>
/// The rules of a field rule's rows. Only new rows are checked, so a legacy rule (which may point at a question no
/// longer on the survey, repeat an action or use an operator no longer offered) stays editable.
/// </summary>
public static class SurveyFieldRuleCheck
{
    private const string CheckBoxType = "Multiple CheckBox";
    private static readonly string[] CheckBoxOperators = ["Contains", "Not Contains"];
    private static readonly string[] OtherOperators = ["Equal", "Not Equal"];

    /// <summary>
    /// Pairs each requested row with a stored row equal in every value (a blank response value is none), each stored
    /// row at most once.
    /// </summary>
    /// <remarks>Without requested branches or effects (<c>null</c>) the stored ones are kept, unchanged.</remarks>
    public static SurveyFieldRuleChanges Match(
        SaveSurveyFieldRuleDto rule,
        IReadOnlyList<SurveyFieldRuleCondition> conditions,
        IReadOnlyList<SurveyFieldRuleAction> actions,
        IReadOnlyList<SurveyFieldRuleBranch>? branches = null,
        IReadOnlyList<SurveyFieldRuleEffect>? effects = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(actions);
        branches ??= [];
        effects ??= [];

        var (newConditions, removedConditions) = Pair(
            rule.Conditions.Select(c => c with { ResponseValue = NoneWhenBlank(c.ResponseValue) }),
            conditions,
            c => (c.QuestionId, c.ComparisonOperatorId, c.ResponseId, c.ResponseValue),
            c => (c.QuestionId, c.ComparisonOperatorId, c.ResponseId, NoneWhenBlank(c.ResponseValue)));
        var (newActions, removedActions) = Pair(
            rule.Actions,
            actions,
            a => (a.QuestionId, a.ActionId),
            a => (a.QuestionId, a.ActionId));

        (IReadOnlyList<SurveyFieldRuleBranchInputDto> newBranches, IReadOnlyList<SurveyFieldRuleBranch> removedBranches) =
            rule.Branches is null
            ? ([], [])
            : Pair(
                rule.Branches,
                branches,
                b => (b.Type, b.SectionId, SurveyRuleEndings.Serialize(b.Ending)),
                b => (b.BranchType, b.SectionId, b.EndingJson));

        (IReadOnlyList<SurveyFieldRuleEffectInputDto> newEffects, IReadOnlyList<SurveyFieldRuleEffect> removedEffects) =
            rule.Effects is null
            ? ([], [])
            : Pair(
                rule.Effects.Select(e => e with { Value = NoneWhenBlank(e.Value) }),
                effects,
                e => (e.Type, e.QuestionId, e.ResponseId, e.Value),
                e => (e.EffectType, e.QuestionId, e.ResponseId, NoneWhenBlank(e.Value)));

        return new SurveyFieldRuleChanges(newConditions, newActions, removedConditions, removedActions)
        {
            NewBranches = newBranches,
            RemovedBranches = removedBranches,
            NewEffects = newEffects,
            RemovedEffects = removedEffects
        };
    }

    /// <summary>The first rule a new row breaks, or null.</summary>
    public static RuleViolation? Check(
        SaveSurveyFieldRuleDto rule, SurveyFieldRuleChanges changes, SurveyFieldRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(context);

        foreach (var condition in changes.NewConditions)
        {
            if (CheckCondition(condition, context) is { } violation)
            {
                return violation;
            }
        }

        var actionCounts = rule.Actions.GroupBy(a => a.QuestionId).ToDictionary(g => g.Key, g => g.Count());
        foreach (var action in changes.NewActions)
        {
            if (!context.QuestionTypes.ContainsKey(action.QuestionId))
            {
                return NotOnSurvey(action.QuestionId);
            }

            if (!context.ActionIds.Contains(action.ActionId))
            {
                return RuleViolation.Invalid($"Action {action.ActionId} does not exist.");
            }

            if (actionCounts[action.QuestionId] > 1)
            {
                return RuleViolation.Invalid($"Question {action.QuestionId} has more than one action in the rule.");
            }
        }

        var effects = rule.Effects ?? [];
        var targets = actionCounts.Keys.Concat(effects.Select(e => e.QuestionId)).ToHashSet();
        var sources = rule.Conditions.Select(c => c.QuestionId).ToHashSet();
        var onBothSides = changes.NewConditions.Select(c => c.QuestionId).Where(targets.Contains)
            .Concat(changes.NewActions.Select(a => a.QuestionId).Where(sources.Contains))
            .Concat(changes.NewEffects.Select(e => e.QuestionId).Where(sources.Contains));
        foreach (int questionId in onBothSides)
        {
            return RuleViolation.Invalid($"Question {questionId} cannot be both a condition and an action of one rule.");
        }

        return CheckEffects(effects, changes, context)
            ?? CheckBranches(rule.Branches ?? [], changes, sources, context.Layout);
    }

    /// <summary>
    /// New effects: a question on the survey, each type once per question, not both enabled and disabled, and a set
    /// value the question can take (one of its options, or a value in its type's format).
    /// </summary>
    private static RuleViolation? CheckEffects(
        IReadOnlyList<SurveyFieldRuleEffectInputDto> effects, SurveyFieldRuleChanges changes, SurveyFieldRuleContext context)
    {
        foreach (var effect in changes.NewEffects)
        {
            int questionId = effect.QuestionId;
            if (!context.QuestionTypes.TryGetValue(questionId, out string? type))
            {
                return NotOnSurvey(questionId);
            }

            var onQuestion = effects.Where(e => e.QuestionId == questionId).ToList();
            if (onQuestion.Count(e => e.Type == effect.Type) > 1)
            {
                return RuleViolation.Invalid($"Question {questionId} has the action {effect.Type} more than once in the rule.");
            }

            if (onQuestion.Any(e => e.Type == SurveyRuleEffectTypes.Enable) && onQuestion.Any(e => e.Type == SurveyRuleEffectTypes.Disable))
            {
                return RuleViolation.Invalid($"Question {questionId} cannot be both enabled and disabled by one rule.");
            }

            if (effect.Type == SurveyRuleEffectTypes.SetValue && CheckSetValue(effect, type, context) is { } violation)
            {
                return violation;
            }
        }

        return null;
    }

    private static RuleViolation? CheckSetValue(SurveyFieldRuleEffectInputDto effect, string type, SurveyFieldRuleContext context)
    {
        int questionId = effect.QuestionId;
        if (SurveyRuleEffectTypes.OptionTypes.Contains(type, StringComparer.OrdinalIgnoreCase))
        {
            return effect.ResponseId is { } responseId
                && context.ResponseIds.TryGetValue(questionId, out var responses)
                && responses.Contains(responseId)
                ? null
                : RuleViolation.Invalid($"Question {questionId} needs one of its responses.");
        }

        if (!SurveyRuleEffectTypes.TypedTypes.Contains(type, StringComparer.OrdinalIgnoreCase))
        {
            return RuleViolation.Invalid($"Question {questionId} is a {type} question, which a rule cannot give an answer.");
        }

        if (effect.Value is null)
        {
            return RuleViolation.Invalid($"Question {questionId} needs a value.");
        }

        var question = new SurveyQuestionDto
        {
            QuestionId = questionId,
            QuestionTypeName = type,
            Settings = context.Settings.GetValueOrDefault(questionId)
        };
        return SurveyAnswerFormats.Check(question, effect.Value) is { } message
            ? RuleViolation.Invalid($"Question {questionId}: {message}")
            : null;
    }

    /// <summary>
    /// New branches, and every go-to when a condition is new (a changed condition can move where the rule is decided):
    /// a section on the survey, one branch per section, one go-to or end per rule, a shown or hidden section not holding
    /// a condition's question, and a go-to section after the condition questions.
    /// </summary>
    private static RuleViolation? CheckBranches(
        IReadOnlyList<SurveyFieldRuleBranchInputDto> branches,
        SurveyFieldRuleChanges changes,
        IReadOnlySet<int> sources,
        SurveySectionLayout layout)
    {
        if (changes.NewBranches.Count == 0 && (changes.NewConditions.Count == 0 || !branches.Any(b => b.Type == SurveyRuleBranchTypes.GoToSection)))
        {
            return null;
        }

        var sectionCounts = branches.Where(b => b.SectionId is not null)
            .GroupBy(b => b.SectionId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
        bool newJump = changes.NewBranches.Any(b => SurveyRuleBranchTypes.IsJump(b.Type));
        if (newJump && branches.Count(b => SurveyRuleBranchTypes.IsJump(b.Type)) > 1)
        {
            return RuleViolation.Invalid("A rule can go to one section or end the survey, not more.");
        }

        foreach (var branch in changes.NewBranches.Where(b => b.SectionId is not null))
        {
            int sectionId = branch.SectionId!.Value;
            if (!layout.HasSection(sectionId))
            {
                return RuleViolation.Invalid($"Section {sectionId} is not on the survey.");
            }

            if (sectionCounts[sectionId] > 1)
            {
                return RuleViolation.Invalid($"Section {sectionId} has more than one branch in the rule.");
            }

            if (branch.Type != SurveyRuleBranchTypes.GoToSection && layout.SectionHoldsAny(sectionId, sources))
            {
                return RuleViolation.Invalid($"Section {sectionId} holds a question of the rule's conditions, so the rule cannot show or hide it.");
            }
        }

        var goTos = changes.NewConditions.Count > 0
            ? branches.Where(b => b.Type == SurveyRuleBranchTypes.GoToSection)
            : changes.NewBranches.Where(b => b.Type == SurveyRuleBranchTypes.GoToSection);
        foreach (int sectionId in goTos.Select(b => b.SectionId!.Value))
        {
            if (!layout.ComesAfter(sectionId, sources))
            {
                return RuleViolation.Invalid($"Section {sectionId} does not come after the rule's questions, so the rule cannot go to it.");
            }
        }

        return null;
    }

    private static RuleViolation? CheckCondition(SurveyFieldRuleConditionInputDto condition, SurveyFieldRuleContext context)
    {
        int questionId = condition.QuestionId;
        if (!context.QuestionTypes.TryGetValue(questionId, out string? type))
        {
            return NotOnSurvey(questionId);
        }

        if (!context.Operators.TryGetValue(condition.ComparisonOperatorId, out string? comparison))
        {
            return RuleViolation.Invalid($"Comparison operator {condition.ComparisonOperatorId} does not exist.");
        }

        string[] allowed = string.Equals(type, CheckBoxType, StringComparison.OrdinalIgnoreCase) ? CheckBoxOperators : OtherOperators;
        if (!allowed.Contains(comparison, StringComparer.OrdinalIgnoreCase))
        {
            return RuleViolation.Invalid($"Question {questionId} does not allow the operator {comparison}.");
        }

        if (context.ResponseIds.TryGetValue(questionId, out var responses) && responses.Count > 0)
        {
            return condition.ResponseId is { } responseId && responses.Contains(responseId) && condition.ResponseValue is null
                ? null
                : RuleViolation.Invalid($"Question {questionId} needs one of its responses.");
        }

        return condition.ResponseId is null && condition.ResponseValue is not null
            ? null
            : RuleViolation.Invalid($"Question {questionId} needs a response value.");
    }

    private static RuleViolation NotOnSurvey(int questionId)
    {
        return RuleViolation.Invalid($"Question {questionId} is not on the survey.");
    }

    private static string? NoneWhenBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>The requested rows without a stored equal, and the stored rows left over.</summary>
    private static (IReadOnlyList<TRequested> Added, IReadOnlyList<TStored> Removed) Pair<TRequested, TStored, TKey>(
        IEnumerable<TRequested> requested,
        IReadOnlyList<TStored> stored,
        Func<TRequested, TKey> requestedKey,
        Func<TStored, TKey> storedKey)
        where TStored : class
        where TKey : notnull
    {
        var unmatched = stored.GroupBy(storedKey).ToDictionary(g => g.Key, g => new Queue<TStored>(g));
        List<TRequested> added = [];
        HashSet<TStored> kept = new(ReferenceEqualityComparer.Instance);
        foreach (var row in requested)
        {
            if (unmatched.TryGetValue(requestedKey(row), out var equals) && equals.TryDequeue(out var match))
            {
                kept.Add(match);
            }
            else
            {
                added.Add(row);
            }
        }

        return (added, [.. stored.Where(row => !kept.Contains(row))]);
    }
}
