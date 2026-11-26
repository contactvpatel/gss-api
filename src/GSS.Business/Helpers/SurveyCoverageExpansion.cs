using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Helpers;

namespace GSS.Business.Helpers;

/// <summary>
/// Turns a coverage selection into rows, as the legacy app does: the narrowest list picked decides them (zones, then
/// centers, then center types, then regions), and nothing picked is one row for everything at the schedule's level.
/// </summary>
public static class SurveyCoverageExpansion
{
    /// <summary>The rows of the selection, or why it makes none.</summary>
    public static (IReadOnlyList<SurveyCoverageKey> Rows, RuleViolation? Violation) Expand(
        SurveyCoverageLevels levels,
        SurveyCoverageSelectionDto selection,
        IReadOnlyList<MisEntityDto> entities,
        IReadOnlyList<MisEntityTypeDto> entityTypes)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(entityTypes);

        var regions = selection.RegionIds ?? [];
        var types = selection.CenterTypeIds ?? [];
        var centers = selection.CenterIds ?? [];
        var zones = selection.ZoneIds ?? [];

        if (levels.Kind == CoverageLevel.Region && (types.Count > 0 || centers.Count > 0 || zones.Count > 0))
        {
            return Invalid("The schedule's geo level does not take center types, centers or zones.");
        }

        if (levels.Kind == CoverageLevel.Center && zones.Count > 0)
        {
            return Invalid("The schedule's geo level does not take zones.");
        }

        var known = entities.Select(e => ((int?)e.GeoLevelId, e.EntityId)).ToHashSet();
        var knownTypes = entityTypes.Select(t => ((int?)t.GeoLevelId, t.EntityTypeId)).ToHashSet();
        string? missing =
            FirstMissing("Region", regions, levels.RegionGeoLevelId, known)
            ?? FirstMissing("Center type", types, levels.CenterGeoLevelId, knownTypes)
            ?? FirstMissing("Center", centers, levels.CenterGeoLevelId, known)
            ?? FirstMissing("Zone", zones, levels.ZoneGeoLevelId, known);
        if (missing is not null)
        {
            return Invalid(missing);
        }

        // The legacy assignment ignores center type rows under a zone schedule, so nobody would be assigned.
        if (levels.Kind == CoverageLevel.Zone && types.Count > 0
            && regions.Count == 0 && centers.Count == 0 && zones.Count == 0)
        {
            return Invalid("Also pick regions, centers or zones: center types alone assign nobody on a zone schedule.");
        }

        bool byTypeInRegion = zones.Count == 0 && centers.Count == 0 && types.Count > 0 && regions.Count > 0;
        long count = zones.Count > 0 ? zones.Count
            : centers.Count > 0 ? centers.Count
            : byTypeInRegion ? (long)regions.Count * types.Count
            : types.Count > 0 ? types.Count
            : regions.Count;
        if (count > BatchLimits.MaxBatchSize)
        {
            return Invalid($"The selection makes {count} rows; the most is {BatchLimits.MaxBatchSize}.");
        }

        // Every ID passed above, so a level with picked IDs exists (hence .Value).
        IEnumerable<SurveyCoverageKey> rows =
            zones.Count > 0 ? zones.Select(id => new SurveyCoverageKey(levels.ZoneGeoLevelId!.Value, null, id))
            : centers.Count > 0 ? centers.Select(id => new SurveyCoverageKey(levels.CenterGeoLevelId!.Value, null, id))
            : byTypeInRegion ? regions.SelectMany(
                region => types.Select(type => new SurveyCoverageKey(levels.RegionGeoLevelId!.Value, type, region)))
            : types.Count > 0 ? types.Select(type => new SurveyCoverageKey(levels.CenterGeoLevelId!.Value, type, null))
            : regions.Count > 0 ? regions.Select(id => new SurveyCoverageKey(levels.RegionGeoLevelId!.Value, null, id))
            : [new SurveyCoverageKey(levels.ScheduleGeoLevelId, null, null)];

        return ([.. rows], null);
    }

    private static string? FirstMissing(
        string what, IReadOnlyList<int> ids, int? geoLevelId, HashSet<(int?, int)> known)
    {
        foreach (int id in ids)
        {
            if (geoLevelId is null || !known.Contains((geoLevelId, id)))
            {
                return $"{what} {id} does not exist.";
            }
        }

        return null;
    }

    private static (IReadOnlyList<SurveyCoverageKey> Rows, RuleViolation? Violation) Invalid(string message)
    {
        return ([], RuleViolation.Invalid(message));
    }
}
