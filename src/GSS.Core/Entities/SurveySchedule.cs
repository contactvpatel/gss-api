namespace GSS.Core.Entities;

/// <summary>
/// When and how often a Karyakar Report survey runs (<c>dbo.SurveySchedule</c>).
/// </summary>
public class SurveySchedule : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyScheduleId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyScheduleId;
        set => SurveyScheduleId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>MIS geo level the survey is run at.</summary>
    public int GeoLevelId { get; set; }

    /// <summary>First day (a <c>date</c> column).</summary>
    public DateTime StartDate { get; set; }

    /// <summary>Last day (a <c>date</c> column).</summary>
    public DateTime EndDate { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>SurveyFrequencyTypeId</c> code group.</summary>
    public int SurveyFrequencyTypeId { get; set; }

    /// <summary>True when a survey can be created outside the schedule.</summary>
    public bool AllowOnDemandSurveyCreation { get; set; }
}
