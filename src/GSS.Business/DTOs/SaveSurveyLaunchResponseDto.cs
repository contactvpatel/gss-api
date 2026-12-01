namespace GSS.Business.DTOs;

/// <summary>
/// The answers a respondent saves. Who answers, and for which event, occurrence and person, comes from the launch.
/// </summary>
public sealed record SaveSurveyLaunchResponseDto
{
    /// <summary>One answer per question shown; a question left out keeps its saved answer.</summary>
    public IReadOnlyList<SurveyLaunchAnswerDto> Answers { get; init; } = [];

    /// <summary>The respondent chose to answer anonymously (only for surveys where that is optional).</summary>
    public bool Anonymous { get; init; }
}
