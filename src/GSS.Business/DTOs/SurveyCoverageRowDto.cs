namespace GSS.Business.DTOs;

/// <summary>One coverage row. A name is null when MIS no longer knows the ID.</summary>
public sealed record SurveyCoverageRowDto
{
    /// <summary>Coverage row ID.</summary>
    public int SurveyEntityId { get; init; }

    /// <summary>MIS geo level of the row.</summary>
    public int GeoLevelId { get; init; }

    /// <summary>Name of the geo level.</summary>
    public string? GeoLevelName { get; init; }

    /// <summary>MIS entity type, or null for every type.</summary>
    public int? EntityTypeId { get; init; }

    /// <summary>Name of the entity type.</summary>
    public string? EntityTypeName { get; init; }

    /// <summary>MIS entity, or null for every entity.</summary>
    public int? EntityId { get; init; }

    /// <summary>Name of the entity.</summary>
    public string? EntityName { get; init; }
}
