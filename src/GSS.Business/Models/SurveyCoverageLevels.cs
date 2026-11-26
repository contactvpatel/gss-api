namespace GSS.Business.Models;

/// <summary>The kind of geo level a survey is scheduled at, which decides what its coverage can pick.</summary>
public enum CoverageLevel
{
    /// <summary>Region.</summary>
    Region,

    /// <summary>Center, or Center/Hari Mandir.</summary>
    Center,

    /// <summary>Zone, or Parasabha.</summary>
    Zone
}

/// <summary>
/// A schedule's geo level and the division's geo level of each kind; null for a kind the division lacks.
/// </summary>
public sealed record SurveyCoverageLevels(
    CoverageLevel Kind, int ScheduleGeoLevelId, int? RegionGeoLevelId, int? CenterGeoLevelId, int? ZoneGeoLevelId);
