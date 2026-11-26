namespace GSS.Business.DTOs;

/// <summary>
/// One action of a field rule.
/// </summary>
public sealed record SurveyFieldRuleActionDto
{
    /// <summary>Unique identifier of the action.</summary>
    public int SurveyFieldRuleActionId { get; init; }

    /// <summary>The question shown or hidden.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string QuestionName { get; init; } = string.Empty;

    /// <summary>Action code.</summary>
    public int ActionId { get; init; }
}
