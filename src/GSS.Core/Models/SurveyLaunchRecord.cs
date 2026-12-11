namespace GSS.Core.Models;

/// <summary>
/// One opening of a survey for a respondent (<c>dbo.SurveyLaunch</c>): the context the respondent's answers are saved
/// with. Not an entity: no soft delete, no audit columns; rows run out at <see cref="ExpiresAt"/>.
/// </summary>
public sealed class SurveyLaunchRecord
{
    /// <summary>Identity column.</summary>
    public int SurveyLaunchId { get; set; }

    /// <summary>The opaque ID the respondent's page knows the launch by.</summary>
    public Guid LaunchKey { get; set; }

    /// <summary>Where the launch came from: <see cref="SurveyLaunchSources"/>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>The host application the response belongs to.</summary>
    public Guid ApplicationId { get; set; }

    /// <summary>Who answers: the responses' CreatedBy and LastUpdatedBy.</summary>
    public int UserId { get; set; }

    /// <summary>The respondent's role, when known.</summary>
    public int? RoleId { get; set; }

    /// <summary>The respondent's MIS position, when known.</summary>
    public int? PositionId { get; set; }

    /// <summary>The event (EMS) or event survey (ERS) the answers are for.</summary>
    public int? EventId { get; set; }

    /// <summary>The entity the answers are for.</summary>
    public int? EntityId { get; set; }

    /// <summary>The geo level of that entity.</summary>
    public int? GeoLevelId { get; set; }

    /// <summary>The department the answers are for.</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The survey occurrence (Karyakar report) the answers are for.</summary>
    public int? SurveyOccurrenceId { get; set; }

    /// <summary>Whose answers they are (an ERS member or family member).</summary>
    public int? PersonId { get; set; }

    /// <summary>That person's centre.</summary>
    public int? PersonEntityId { get; set; }

    /// <summary><see cref="SurveyLaunchModes"/>: answers may be saved, or only shown.</summary>
    public string Mode { get; set; } = SurveyLaunchModes.Respond;

    /// <summary>The look the host asked for (legacy <c>theme</c>, e.g. EMS); null for the survey's own design only.</summary>
    public string? HostTheme { get; set; }

    /// <summary>Answers to show before the respondent types, as a JSON object of question ID to text; null for none.</summary>
    public string? PrefillJson { get; set; }

    /// <summary>When the launch was made (UTC).</summary>
    public DateTime Created { get; set; }

    /// <summary>When the launch runs out (UTC).</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>When a public share-link launch saved its one response (UTC); null until then and for other sources.</summary>
    public DateTime? ConsumedAt { get; set; }
}

/// <summary>Values of <see cref="SurveyLaunchRecord.Source"/>.</summary>
public static class SurveyLaunchSources
{
    /// <summary>Made from an old EMS/ERS survey URL; answered without sign-in, like the old MVC page.</summary>
    public const string LegacyUrl = "LegacyUrl";

    /// <summary>Asked for by a host API; reserved for the launch-ticket integration.</summary>
    public const string HostApi = "HostApi";

    /// <summary>Made through a public share link; answered without sign-in, once per launch.</summary>
    public const string PublicLink = "PublicLink";

    /// <summary>Made through a signed-in share link; answered by the signed-in person.</summary>
    public const string SsoLink = "SsoLink";
}

/// <summary>Values of <see cref="SurveyLaunchRecord.Mode"/>.</summary>
public static class SurveyLaunchModes
{
    /// <summary>Answers may be saved.</summary>
    public const string Respond = "Respond";

    /// <summary>Answers are only shown (legacy <c>isViewOnlyMode</c>).</summary>
    public const string View = "View";
}
