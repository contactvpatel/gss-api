namespace GSS.Business.DTOs;

/// <summary>
/// How far a survey is: each wizard step and whether the survey can be published.
/// </summary>
public sealed record SurveyProgressDto
{
    /// <summary>True when no step that blocks publishing has an issue.</summary>
    public bool CanPublish { get; init; }

    /// <summary>True when the survey is published.</summary>
    public bool IsActive { get; init; }

    /// <summary>Every step, in wizard order.</summary>
    public IReadOnlyList<SurveyStepDto> Steps { get; init; } = [];
}
