namespace GSS.Business.DTOs;

/// <summary>
/// A month a survey can be assigned for.
/// </summary>
public sealed record SurveyAssignmentPeriodDto
{
    /// <summary>The month, written yyyy-MM.</summary>
    public string Period { get; init; } = string.Empty;

    /// <summary>Report dates in the month, oldest first.</summary>
    public IReadOnlyList<DateOnly> Dates { get; init; } = [];

    /// <summary>Those of the dates at least one assignment already has.</summary>
    public IReadOnlyList<DateOnly> AssignedDates { get; init; } = [];
}
