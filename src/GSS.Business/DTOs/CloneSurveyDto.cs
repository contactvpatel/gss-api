namespace GSS.Business.DTOs;

/// <summary>
/// A copy to make of a survey.
/// </summary>
public sealed record CloneSurveyDto
{
    /// <summary>Name of the new survey (at most 250 characters).</summary>
    public string Name { get; init; } = string.Empty;
}
