namespace GSS.Core.Models;

/// <summary>How far a live survey has got: what exists for it that a later change would break.</summary>
public sealed class SurveyActivity
{
    /// <summary>The survey.</summary>
    public int SurveyId { get; init; }

    /// <summary>True when the survey has assignments.</summary>
    public bool IsAssigned { get; init; }

    /// <summary>True when answers have been collected for the survey.</summary>
    public bool IsAnswered { get; init; }
}
