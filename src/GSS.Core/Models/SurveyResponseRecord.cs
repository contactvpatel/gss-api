namespace GSS.Core.Models;

/// <summary>
/// A saved set of answers (<c>dbo.SurveyResponse</c>, the legacy table). Written by respondents, who need not be
/// signed in, so it is not an entity: the audit user is the launch's respondent, not the request's user.
/// </summary>
public sealed class SurveyResponseRecord
{
    /// <summary>Identity column.</summary>
    public int SurveyResponseId { get; set; }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>The event (EMS) or event survey (ERS).</summary>
    public int? EventId { get; set; }

    /// <summary>The geo level.</summary>
    public int? GeoLevelId { get; set; }

    /// <summary>The entity.</summary>
    public int? EntityId { get; set; }

    /// <summary>The department.</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The respondent's role.</summary>
    public int? RoleId { get; set; }

    /// <summary>The respondent's position.</summary>
    public int? PositionId { get; set; }

    /// <summary>The survey occurrence.</summary>
    public int? SurveyOccurrenceId { get; set; }

    /// <summary>The host application.</summary>
    public Guid ApplicationId { get; set; }

    /// <summary>Whose answers they are; null for an anonymous answer.</summary>
    public int? PersonId { get; set; }

    /// <summary>That person's centre.</summary>
    public int? PersonEntityId { get; set; }

    /// <summary>When first saved (UTC).</summary>
    public DateTime Created { get; set; }

    /// <summary>Who first saved it.</summary>
    public int CreatedBy { get; set; }

    /// <summary>When last saved (UTC).</summary>
    public DateTime LastUpdated { get; set; }

    /// <summary>Who last saved it.</summary>
    public int LastUpdatedBy { get; set; }
}

/// <summary>One answer of a <see cref="SurveyResponseRecord"/> (<c>dbo.SurveyResponseAnswer</c>).</summary>
public sealed class SurveyResponseAnswerRecord
{
    /// <summary>Identity column; 0 for an answer not saved yet.</summary>
    public int SurveyResponseAnswerId { get; set; }

    /// <summary>The response.</summary>
    public int SurveyResponseId { get; set; }

    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>The chosen option (or MIS entity or person for an MIS drop down); null for a typed answer.</summary>
    public int? ResponseId { get; set; }

    /// <summary>The typed or encoded answer, as the old answer form stored it.</summary>
    public string? Value { get; set; }
}

/// <summary>
/// Which existing response an opened survey shows and updates: same survey and application; with an event, also that
/// event (and that person when one is named); with an occurrence, also that occurrence. Only a lookup that names an
/// event or an occurrence finds one (<see cref="NamesAResponse"/>); the old answer form also matched any response of
/// the survey without them (legacy quirk Q2, dropped).
/// </summary>
public sealed record SurveyResponseLookup(
    int SurveyId, Guid ApplicationId, int? EventId, int? SurveyOccurrenceId, int? PersonId)
{
    /// <summary>
    /// Whether the link's own values name a response: an event or an occurrence. Without them nothing is loaded and a
    /// save adds a new response, so a link never shows or overwrites answers someone else gave.
    /// </summary>
    public bool NamesAResponse => EventId is not null || SurveyOccurrenceId is not null;

    /// <summary>
    /// The name saves of this lookup are serialized under: exactly the values the lookup filters by, so two lookups
    /// that find the same response always share it. The person counts only with an event, as in the lookup.
    /// </summary>
    public string LockName()
    {
        int? person = EventId is null ? null : PersonId;
        return string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"survey-response:{SurveyId}:{ApplicationId:N}:{EventId}:{SurveyOccurrenceId}:{person}");
    }
}
