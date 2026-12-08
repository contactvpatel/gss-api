namespace GSS.Business.DTOs;

/// <summary>
/// One effect of a field rule on a question.
/// </summary>
public sealed record SurveyFieldRuleEffectDto
{
    /// <summary>Unique identifier of the effect.</summary>
    public int SurveyFieldRuleEffectId { get; init; }

    /// <summary><c>Require</c>, <c>Enable</c>, <c>Disable</c> or <c>SetValue</c>.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>The question the rule acts on.</summary>
    public int QuestionId { get; init; }

    /// <summary>The question's text; empty when the question is gone.</summary>
    public string QuestionName { get; init; } = string.Empty;

    /// <summary>The option a <c>SetValue</c> chooses; null otherwise.</summary>
    public int? ResponseId { get; init; }

    /// <summary>The option's name; empty when the option was deleted, null when there is no option.</summary>
    public string? ResponseName { get; init; }

    /// <summary>The typed value a <c>SetValue</c> enters; null otherwise.</summary>
    public string? Value { get; init; }
}
