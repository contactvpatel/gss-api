namespace GSS.Business.DTOs;

/// <summary>
/// The surveys that use a question or a response.
/// </summary>
public sealed record UsingSurveysDto
{
    /// <summary>The surveys of the caller's departments that use it, by name.</summary>
    public IReadOnlyList<UsingSurveyDto> Surveys { get; init; } = [];

    /// <summary>How many surveys of other departments use it; they are not named.</summary>
    public int OtherSurveyCount { get; init; }
}
