namespace GSS.Business.DTOs;

/// <summary>What coverage can be picked from. A list the schedule's geo level does not take is empty.</summary>
public sealed record SurveyCoverageOptionsDto
{
    /// <summary>Regions.</summary>
    public IReadOnlyList<SurveyPickDto> Regions { get; init; } = [];

    /// <summary>Center types.</summary>
    public IReadOnlyList<SurveyPickDto> CenterTypes { get; init; } = [];

    /// <summary>Centers, narrowed by the picked regions and center types.</summary>
    public IReadOnlyList<SurveyPickDto> Centers { get; init; } = [];

    /// <summary>Zones, narrowed by the picked centers, or else the picked regions and center types.</summary>
    public IReadOnlyList<SurveyPickDto> Zones { get; init; } = [];
}
