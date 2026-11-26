namespace GSS.Core.Models;

/// <summary>How many active rows a survey has in the tables of the Karyakar Report steps.</summary>
public sealed class SurveyStepCounts
{
    /// <summary>Schedules (<c>dbo.SurveySchedule</c>).</summary>
    public int Schedules { get; init; }

    /// <summary>Owners of the <c>Primary</c> type (<c>dbo.SurveyOwner</c>).</summary>
    public int PrimaryOwners { get; init; }

    /// <summary>Coverage rows (<c>dbo.SurveyEntity</c>).</summary>
    public int CoverageRows { get; init; }
}
