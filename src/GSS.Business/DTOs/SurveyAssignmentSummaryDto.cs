namespace GSS.Business.DTOs;

/// <summary>
/// What assigning a survey adds, or has added.
/// </summary>
public sealed record SurveyAssignmentSummaryDto
{
    /// <summary>Report dates of the chosen periods, oldest first.</summary>
    public IReadOnlyList<DateOnly> Dates { get; init; } = [];

    /// <summary>Entities the survey's coverage stands for.</summary>
    public int CoveredEntityCount { get; init; }

    /// <summary>Covered entities with a primary owner position.</summary>
    public int AssignableEntityCount { get; init; }

    /// <summary>Primary owner positions in those entities.</summary>
    public int PrimaryPositionCount { get; init; }

    /// <summary>Primary positions nobody holds; they are assigned without a person.</summary>
    public int VacantPositionCount { get; init; }

    /// <summary>Assignments to add.</summary>
    public int NewAssignmentCount { get; init; }

    /// <summary>Further owners to add.</summary>
    public int NewOwnerCount { get; init; }

    /// <summary>Report dates to add, counted per assignment.</summary>
    public int NewOccurrenceCount { get; init; }

    /// <summary>Chosen report dates already assigned, counted per assignment.</summary>
    public int ExistingOccurrenceCount { get; init; }

    /// <summary>Coverage rows that stand for no entity at the schedule's level.</summary>
    public int IgnoredCoverageRowCount { get; init; }

    /// <summary>Every covered entity, by name.</summary>
    public IReadOnlyList<SurveyAssignmentEntityDto> Entities { get; init; } = [];
}
