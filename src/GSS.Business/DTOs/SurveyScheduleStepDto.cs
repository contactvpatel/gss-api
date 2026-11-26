namespace GSS.Business.DTOs;

/// <summary>A survey's schedule step.</summary>
public sealed record SurveyScheduleStepDto
{
    /// <summary>The schedule, or null when the survey has none.</summary>
    public SurveyScheduleDto? Schedule { get; init; }

    /// <summary>Geo levels the survey can be scheduled at.</summary>
    public IReadOnlyList<MisGeoLevelDto> GeoLevels { get; init; } = [];
}
