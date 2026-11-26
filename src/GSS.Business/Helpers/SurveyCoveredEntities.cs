using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// Turns coverage rows into the entities to assign at the schedule's level, as the legacy assignment does: a row at a
/// higher level means its children, a row without an entity at the schedule's level means every one of the division,
/// and the combinations the legacy app skips cover nothing.
/// </summary>
public static class SurveyCoveredEntities
{
    /// <summary>Sorts the rows into entities, child queries and ignored rows.</summary>
    public static SurveyCoveragePlan Plan(
        SurveyCoverageLevels schedule,
        IReadOnlyList<MisGeoLevelDto> geoLevels,
        IReadOnlyList<SurveyEntity> rows,
        IReadOnlyList<MisEntityDto> entities)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(geoLevels);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(entities);

        HashSet<int> covered = [];
        List<(int? TypeId, int ParentId)> parents = [];
        int ignored = 0;

        void Every(int? typeId)
        {
            covered.UnionWith(entities
                .Where(e => e.GeoLevelId == schedule.ScheduleGeoLevelId && (typeId is null || e.EntityTypeId == typeId))
                .Select(e => e.EntityId));
        }

        foreach (var row in rows)
        {
            // A region schedule takes the row's entity whatever the row's level and type.
            if (schedule.Kind == CoverageLevel.Region)
            {
                if (row.EntityId is { } region)
                {
                    covered.Add(region);
                }
                else
                {
                    Every(null);
                }

                continue;
            }

            var kind = SurveyGeoLevels.KindOf(geoLevels, row.GeoLevelId);
            switch (kind, row.EntityTypeId, row.EntityId)
            {
                case (CoverageLevel.Region, var type, { } region):
                    parents.Add((type, region));
                    break;
                case (CoverageLevel.Center, var type, null) when schedule.Kind == CoverageLevel.Center:
                    Every(type);
                    break;
                case (CoverageLevel.Center, _, { } center) when schedule.Kind == CoverageLevel.Center:
                    covered.Add(center);
                    break;
                case (CoverageLevel.Center, null, { } center) when schedule.Kind == CoverageLevel.Zone:
                    parents.Add((null, center));
                    break;
                case (CoverageLevel.Zone, null, null) when schedule.Kind == CoverageLevel.Zone:
                    Every(null);
                    break;
                case (CoverageLevel.Zone, _, { } zone) when schedule.Kind == CoverageLevel.Zone:
                    covered.Add(zone);
                    break;
                default:
                    ignored++;
                    break;
            }
        }

        SurveyChildQuery[] queries =
        [
            .. parents.GroupBy(p => p.TypeId)
                .Select(group => new SurveyChildQuery(group.Key, [.. group.Select(p => p.ParentId).Distinct()]))
        ];

        return new SurveyCoveragePlan(covered, queries, ignored);
    }
}
