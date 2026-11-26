namespace GSS.Business.DTOs;

/// <summary>
/// One action of a field rule: a question to show or hide.
/// </summary>
public sealed record SurveyFieldRuleActionInputDto
{
    /// <summary>A question on the survey.</summary>
    public int QuestionId { get; init; }

    /// <summary>One of the lookup's actions.</summary>
    public int ActionId { get; init; }
}
