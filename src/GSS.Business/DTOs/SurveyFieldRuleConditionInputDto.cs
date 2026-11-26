namespace GSS.Business.DTOs;

/// <summary>
/// One condition of a field rule: an answer to compare with a response or a value.
/// </summary>
public sealed record SurveyFieldRuleConditionInputDto
{
    /// <summary>A question on the survey.</summary>
    public int QuestionId { get; init; }

    /// <summary>One of the lookup's comparison operators.</summary>
    public int ComparisonOperatorId { get; init; }

    /// <summary>The response compared with, for a question with responses.</summary>
    public int? ResponseId { get; init; }

    /// <summary>The value compared with, for a question without responses.</summary>
    public string? ResponseValue { get; init; }
}
