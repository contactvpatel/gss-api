namespace GSS.Business.DTOs;

/// <summary>
/// A survey that uses a question.
/// </summary>
public sealed record QuestionSurveyDto
{
    /// <summary>Survey ID.</summary>
    public int SurveyId { get; init; }

    /// <summary>Survey name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>True when the survey is published.</summary>
    public bool IsActive { get; init; }
}
