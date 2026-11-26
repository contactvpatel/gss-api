using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Which of a division's geo levels a survey can be scheduled at. MIS identifies the levels by name, and divisions
/// differ in what they call a center and a zone.
/// </summary>
public static class SurveyGeoLevels
{
    private static readonly Dictionary<string, CoverageLevel> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Region"] = CoverageLevel.Region,
        ["Center"] = CoverageLevel.Center,
        ["Center/Hari Mandir"] = CoverageLevel.Center,
        ["Zone"] = CoverageLevel.Zone,
        ["Parasabha"] = CoverageLevel.Zone
    };

    /// <summary>The levels a survey can be scheduled at.</summary>
    public static IReadOnlyList<MisGeoLevelDto> Selectable(IReadOnlyList<MisGeoLevelDto> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        return [.. levels.Where(level => Kinds.ContainsKey(level.Name))];
    }

    /// <summary>
    /// The levels of a schedule at <paramref name="geoLevelId"/>, or null when a survey cannot be scheduled there. The
    /// schedule's own level fills its kind; another kind takes the division's lowest matching ID.
    /// </summary>
    public static SurveyCoverageLevels? ForSchedule(IReadOnlyList<MisGeoLevelDto> levels, int geoLevelId)
    {
        var selectable = Selectable(levels);
        var schedule = selectable.FirstOrDefault(level => level.GeoLevelId == geoLevelId);
        if (schedule is null)
        {
            return null;
        }

        var kind = Kinds[schedule.Name];
        int? Of(CoverageLevel wanted) => wanted == kind
            ? geoLevelId
            : selectable.Where(level => Kinds[level.Name] == wanted).Min(level => (int?)level.GeoLevelId);

        return new SurveyCoverageLevels(
            kind, geoLevelId, Of(CoverageLevel.Region), Of(CoverageLevel.Center), Of(CoverageLevel.Zone));
    }

    /// <summary>The kind of the level, by its name; null when it is unknown or not one the schedule can use.</summary>
    public static CoverageLevel? KindOf(IReadOnlyList<MisGeoLevelDto> levels, int geoLevelId)
    {
        ArgumentNullException.ThrowIfNull(levels);
        var level = levels.FirstOrDefault(l => l.GeoLevelId == geoLevelId);
        return level is not null && Kinds.TryGetValue(level.Name, out var kind) ? kind : null;
    }
}
