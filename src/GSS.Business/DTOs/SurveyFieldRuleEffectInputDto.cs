namespace GSS.Business.DTOs;

/// <summary>
/// One effect of a field rule on a question: make it required, enable or disable it, or set its answer.
/// </summary>
public sealed record SurveyFieldRuleEffectInputDto
{
    /// <summary><c>Require</c>, <c>Enable</c>, <c>Disable</c> or <c>SetValue</c>.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>A question on the survey, not one of the rule's conditions.</summary>
    public int QuestionId { get; init; }

    /// <summary>The option a <c>SetValue</c> chooses, for a question with options; none otherwise.</summary>
    public int? ResponseId { get; init; }

    /// <summary>The value a <c>SetValue</c> enters, for a typed question, in the question's format; none otherwise.</summary>
    public string? Value { get; init; }
}
