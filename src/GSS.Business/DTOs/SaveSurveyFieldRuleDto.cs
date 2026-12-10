namespace GSS.Business.DTOs;

/// <summary>
/// A whole field rule, to create or replace one.
/// </summary>
public sealed record SaveSurveyFieldRuleDto
{
    /// <summary>Name (English and Western European characters).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Whether any or all conditions must match: one of the lookup's logical operators.</summary>
    public int LogicalOperatorId { get; init; }

    /// <summary>Every condition of the rule; at least one.</summary>
    public IReadOnlyList<SurveyFieldRuleConditionInputDto> Conditions { get; init; } = [];

    /// <summary>Every question shown or hidden by the rule. A rule needs at least one action, branch or effect.</summary>
    public IReadOnlyList<SurveyFieldRuleActionInputDto> Actions { get; init; } = [];

    /// <summary>
    /// Every section shown, hidden or gone to, and the end of the survey; null keeps the rule's stored branches, so a
    /// client that knows no branches leaves them as they are.
    /// </summary>
    public IReadOnlyList<SurveyFieldRuleBranchInputDto>? Branches { get; init; }

    /// <summary>
    /// Every question made required, enabled, disabled or given an answer; null keeps the rule's stored effects, so a
    /// client that knows no effects leaves them as they are.
    /// </summary>
    public IReadOnlyList<SurveyFieldRuleEffectInputDto>? Effects { get; init; }
}
