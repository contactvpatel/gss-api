namespace GSS.Business.DTOs;

/// <summary>A survey's whole schedule.</summary>
public sealed record SaveSurveyScheduleDto
{
    /// <summary>MIS geo level the survey is run at.</summary>
    public int GeoLevelId { get; init; }

    /// <summary>First day.</summary>
    public DateOnly StartDate { get; init; }

    /// <summary>Last day.</summary>
    public DateOnly EndDate { get; init; }

    /// <summary>Frequency code ID.</summary>
    public int SurveyFrequencyTypeId { get; init; }

    /// <summary>True when a survey can be created outside the schedule.</summary>
    public bool AllowOnDemandSurveyCreation { get; init; }
}
