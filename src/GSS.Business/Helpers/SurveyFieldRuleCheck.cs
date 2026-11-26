using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>What saving a rule adds and removes. A requested row equal to a stored one is in neither list.</summary>
public sealed record SurveyFieldRuleChanges(
    IReadOnlyList<SurveyFieldRuleConditionInputDto> NewConditions,
    IReadOnlyList<SurveyFieldRuleActionInputDto> NewActions,
    IReadOnlyList<SurveyFieldRuleCondition> RemovedConditions,
    IReadOnlyList<SurveyFieldRuleAction> RemovedActions);

/// <summary>What new rule rows are checked against.</summary>
/// <param name="QuestionTypes">The questions on the survey only: question ID to type name.</param>
/// <param name="ResponseIds">Active response IDs of each question that has responses.</param>
/// <param name="Operators">Active comparison operators: code ID to name.</param>
/// <param name="ActionIds">Active action code IDs.</param>
public sealed record SurveyFieldRuleContext(
    IReadOnlyDictionary<int, string> QuestionTypes,
    IReadOnlyDictionary<int, IReadOnlySet<int>> ResponseIds,
    IReadOnlyDictionary<int, string> Operators,
    IReadOnlySet<int> ActionIds);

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
    public static SurveyFieldRuleChanges Match(
        SaveSurveyFieldRuleDto rule,
        IReadOnlyList<SurveyFieldRuleCondition> conditions,
        IReadOnlyList<SurveyFieldRuleAction> actions)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(actions);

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

        return new SurveyFieldRuleChanges(newConditions, newActions, removedConditions, removedActions);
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

        var sources = rule.Conditions.Select(c => c.QuestionId).ToHashSet();
        var onBothSides = changes.NewConditions.Select(c => c.QuestionId).Where(actionCounts.ContainsKey)
            .Concat(changes.NewActions.Select(a => a.QuestionId).Where(sources.Contains));
        foreach (int questionId in onBothSides)
        {
            return RuleViolation.Invalid($"Question {questionId} cannot be both a condition and an action of one rule.");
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
