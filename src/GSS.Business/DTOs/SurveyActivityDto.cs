namespace GSS.Business.DTOs;

/// <summary>What exists for a survey that limits how it can still change.</summary>
public sealed record SurveyActivityDto
{
    /// <summary>True when the survey has assignments: it can't be deleted and keeps its assignment type.</summary>
    public bool IsAssigned { get; init; }

    /// <summary>True when answers have been collected: it can't be deleted and keeps its assignment type and anonymity.</summary>
    public bool HasAnswers { get; init; }
}
