namespace GSS.Business.DTOs;

/// <summary>A MIS entity (a region, center, zone, ...).</summary>
public sealed record MisEntityDto
{
    /// <summary>Division.</summary>
    public int DivisionId { get; init; }

    /// <summary>Entity identifier.</summary>
    public int EntityId { get; init; }

    /// <summary>Geo level of the entity.</summary>
    public int GeoLevelId { get; init; }

    /// <summary>Entity type.</summary>
    public int EntityTypeId { get; init; }

    /// <summary>Entity name.</summary>
    public required string Name { get; init; }
}
