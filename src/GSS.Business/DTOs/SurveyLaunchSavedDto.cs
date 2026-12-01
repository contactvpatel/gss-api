using GSS.Business.Helpers;

namespace GSS.Business.DTOs;

/// <summary>
/// The outcome of saving answers.
/// </summary>
public sealed record SurveyLaunchSavedDto
{
    /// <summary>The saved answers' ID.</summary>
    public int SurveyResponseId { get; init; }

    /// <summary>True when this save created them; false when it updated earlier answers.</summary>
    public bool Created { get; init; }

    /// <summary>When they were saved (UTC).</summary>
    public DateTime Saved { get; init; }

    /// <summary>
    /// <c>Delivered</c> when the host was told at once, <c>Pending</c> when it will be told by a retry, <c>None</c> when
    /// no host is told (an occurrence survey, or no hook configured for the application).
    /// </summary>
    public string Completion { get; init; } = SurveyCompletionStates.None;
}
