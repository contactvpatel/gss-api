namespace GSS.Business.DTOs;

/// <summary>
/// The surveys a change to a question affects.
/// </summary>
public sealed record QuestionSurveysDto
{
    /// <summary>The surveys of the caller's departments that use the question, by name.</summary>
    public IReadOnlyList<QuestionSurveyDto> Surveys { get; init; } = [];

    /// <summary>How many surveys of other departments use it; they are not named.</summary>
    public int OtherSurveyCount { get; init; }
}
