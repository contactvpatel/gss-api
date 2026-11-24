namespace GSS.Business.DTOs;

/// <summary>
/// A survey type.
/// </summary>
public sealed record SurveyTypeDto
{
    /// <summary>Unique identifier of the survey type.</summary>
    public int SurveyTypeId { get; init; }

    /// <summary>Name of the survey type.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description of the survey type.</summary>
    public string? Description { get; init; }

    /// <summary>Department that owns the survey type.</summary>
    public int DepartmentId { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
