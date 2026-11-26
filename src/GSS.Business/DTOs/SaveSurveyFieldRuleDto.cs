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

    /// <summary>Every action of the rule; at least one.</summary>
    public IReadOnlyList<SurveyFieldRuleActionInputDto> Actions { get; init; } = [];
}
