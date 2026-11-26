namespace GSS.Business.DTOs;

/// <summary>
/// One condition of a field rule.
/// </summary>
public sealed record SurveyFieldRuleConditionDto
{
    /// <summary>Unique identifier of the condition.</summary>
    public int SurveyFieldRuleConditionId { get; init; }

    /// <summary>The question whose answer is compared.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string QuestionName { get; init; } = string.Empty;

    /// <summary>Comparison operator code.</summary>
    public int ComparisonOperatorId { get; init; }

    /// <summary>The response compared with; null for a typed value.</summary>
    public int? ResponseId { get; init; }

    /// <summary>Response text; empty when the response was deleted, null for a typed value.</summary>
    public string? ResponseName { get; init; }

    /// <summary>The typed value compared with; null for a response.</summary>
    public string? ResponseValue { get; init; }
}
