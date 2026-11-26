namespace GSS.Business.DTOs;

/// <summary>A MIS entity type.</summary>
public sealed record MisEntityTypeDto
{
    /// <summary>Division.</summary>
    public int DivisionId { get; init; }

    /// <summary>Geo level of the type.</summary>
    public int GeoLevelId { get; init; }

    /// <summary>Entity type identifier.</summary>
    public int EntityTypeId { get; init; }

    /// <summary>Entity type name.</summary>
    public required string Name { get; init; }
}
