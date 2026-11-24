namespace GSS.Business.DTOs;

/// <summary>
/// A survey sub-type.
/// </summary>
public sealed record SurveySubTypeDto
{
    /// <summary>Unique identifier of the survey sub-type.</summary>
    public int SurveySubTypeId { get; init; }

    /// <summary>Survey type the sub-type belongs to.</summary>
    public int SurveyTypeId { get; init; }

    /// <summary>Name of the survey type the sub-type belongs to; set when listing sub-types.</summary>
    public string? SurveyTypeName { get; init; }

    /// <summary>Name of the survey sub-type.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description of the survey sub-type.</summary>
    public string? Description { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
