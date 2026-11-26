namespace GSS.Business.DTOs;

/// <summary>Who a survey is run for.</summary>
public sealed record SurveyCoverageDto
{
    /// <summary>Geo level of the survey's schedule, or null when it has none.</summary>
    public int? ScheduleGeoLevelId { get; init; }

    /// <summary>The coverage rows.</summary>
    public IReadOnlyList<SurveyCoverageRowDto> Rows { get; init; } = [];
}
