namespace GSS.Business.DTOs;

/// <summary>
/// A field rule of a survey: conditions on answers that show or hide questions.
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

    /// <summary>The actions.</summary>
    public IReadOnlyList<SurveyFieldRuleActionDto> Actions { get; init; } = [];
}
