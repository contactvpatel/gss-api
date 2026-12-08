namespace GSS.Business.DTOs;

/// <summary>
/// A field rule of a survey: conditions on answers that show or hide questions and sections, go to a later section or
/// end the survey.
/// </summary>
public sealed record SurveyFieldRuleDto
{
    /// <summary>Unique identifier of the rule.</summary>
    public int SurveyFieldRuleId { get; init; }

    /// <summary>Name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Whether any or all conditions must match.</summary>
    public int LogicalOperatorId { get; init; }

    /// <summary>Whether the rule is applied; a switched-off rule is kept but shows or hides nothing.</summary>
    public bool IsActive { get; init; }

    /// <summary>The conditions.</summary>
    public IReadOnlyList<SurveyFieldRuleConditionDto> Conditions { get; init; } = [];

    /// <summary>The questions shown or hidden.</summary>
    public IReadOnlyList<SurveyFieldRuleActionDto> Actions { get; init; } = [];

    /// <summary>The sections shown, hidden or gone to, and the end of the survey.</summary>
    public IReadOnlyList<SurveyFieldRuleBranchDto> Branches { get; init; } = [];

    /// <summary>The questions made required, enabled, disabled or given an answer.</summary>
    public IReadOnlyList<SurveyFieldRuleEffectDto> Effects { get; init; } = [];
}
