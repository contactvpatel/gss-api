namespace GSS.Business.DTOs;

/// <summary>
/// What an assignment does for one covered entity.
/// </summary>
public sealed record SurveyAssignmentEntityDto
{
    /// <summary>The entity.</summary>
    public int EntityId { get; init; }

    /// <summary>Entity name; null when MIS no longer knows it.</summary>
    public string? Name { get; init; }

    /// <summary>Positions holding the primary owner role; 0 means the entity is not assigned.</summary>
    public int PrimaryPositionCount { get; init; }

    /// <summary>Primary positions nobody holds.</summary>
    public int VacantPositionCount { get; init; }

    /// <summary>Further owners of the entity's assignments.</summary>
    public int SecondaryOwnerCount { get; init; }

    /// <summary>Report dates to add.</summary>
    public int NewOccurrenceCount { get; init; }

    /// <summary>Report dates already assigned.</summary>
    public int ExistingOccurrenceCount { get; init; }
}
