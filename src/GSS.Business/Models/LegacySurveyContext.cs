namespace GSS.Business.Models;

/// <summary>
/// What an old EMS/ERS survey URL says about the respondent and the answers, as the old MVC page read it.
/// </summary>
public sealed record LegacySurveyContext
{
    /// <summary><c>uid</c>: the respondent's user ID; 0 when missing or not a number (as MVC binding gave).</summary>
    public int UserId { get; init; }

    /// <summary><c>pid</c>: the respondent's MIS position.</summary>
    public int? PositionId { get; init; }

    /// <summary><c>eid</c>: the event (EMS) or event survey (ERS).</summary>
    public int? EventId { get; init; }

    /// <summary><c>rid</c>: the respondent's role.</summary>
    public int? RoleId { get; init; }

    /// <summary><c>entityid</c>: the entity.</summary>
    public int? EntityId { get; init; }

    /// <summary><c>gid</c>: the geo level.</summary>
    public int? GeoLevelId { get; init; }

    /// <summary><c>did</c>: the department.</summary>
    public int? DepartmentId { get; init; }

    /// <summary><c>surveyoccurrenceid</c>: the survey occurrence.</summary>
    public int? SurveyOccurrenceId { get; init; }

    /// <summary><c>aid</c>: the host application, as text; null when missing.</summary>
    public string? ApplicationId { get; init; }

    /// <summary><c>prid</c>: whose answers they are.</summary>
    public int? PersonId { get; init; }

    /// <summary><c>peid</c>: that person's centre.</summary>
    public int? PersonEntityId { get; init; }

    /// <summary><c>familyinfo</c>: JSON of text box answers by question name; null when missing.</summary>
    public string? FamilyInfo { get; init; }

    /// <summary><c>isviewonlymode</c>: answers are only shown.</summary>
    public bool IsViewOnly { get; init; }

    /// <summary><c>theme</c>: the look the host asked for (EMS); null when missing.</summary>
    public string? Theme { get; init; }
}
