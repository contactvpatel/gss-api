namespace GSS.Business.DTOs;

/// <summary>What a survey's coverage is picked from. A missing or empty list means every one.</summary>
public sealed record SurveyCoverageSelectionDto
{
    /// <summary>Regions.</summary>
    public IReadOnlyList<int>? RegionIds { get; init; }

    /// <summary>Center types.</summary>
    public IReadOnlyList<int>? CenterTypeIds { get; init; }

    /// <summary>Centers.</summary>
    public IReadOnlyList<int>? CenterIds { get; init; }

    /// <summary>Zones.</summary>
    public IReadOnlyList<int>? ZoneIds { get; init; }
}
