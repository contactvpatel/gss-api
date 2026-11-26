namespace GSS.Business.DTOs;

/// <summary>
/// The months to assign a survey for.
/// </summary>
public sealed record SurveyAssignmentRequestDto
{
    /// <summary>Months written yyyy-MM (1 to 1000, no repeats).</summary>
    public IReadOnlyList<string> Periods { get; init; } = [];
}
