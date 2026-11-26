namespace GSS.Business.DTOs;

/// <summary>A MIS geo level.</summary>
public sealed record MisGeoLevelDto
{
    /// <summary>Division.</summary>
    public int DivisionId { get; init; }

    /// <summary>Geo level identifier.</summary>
    public int GeoLevelId { get; init; }

    /// <summary>Geo level name.</summary>
    public required string Name { get; init; }
}
