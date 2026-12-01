using GSS.Business.Helpers;

namespace GSS.Business.DTOs;

/// <summary>
/// Everything a respondent's page needs to show an opened survey: the survey as it is drawn, the answers saved before
/// (with any prefilled text), the choices of drop downs filled from MIS, and whether answers may be saved.
/// </summary>
public sealed record SurveyLaunchFormDto
{
    /// <summary>The launch, for saving and reloading.</summary>
    public Guid LaunchId { get; init; }

    /// <summary>When the launch runs out (UTC). After that the page opens the survey again from its link.</summary>
    public DateTime ExpiresAt { get; init; }

    /// <summary><c>Respond</c> (answers may be saved) or <c>View</c> (only shown).</summary>
    public string Mode { get; init; } = string.Empty;

    /// <summary>The look the host asked for, e.g. <c>ems</c>; null for the survey's design only.</summary>
    public string? HostTheme { get; init; }

    /// <summary><c>No</c>, <c>Yes</c> (answers are always anonymous) or <c>Optional</c> (the respondent chooses).</summary>
    public string Anonymity { get; init; } = SurveyAnonymity.No;

    /// <summary>The saved answers' ID; null when nothing was saved yet.</summary>
    public int? SurveyResponseId { get; init; }

    /// <summary>The survey as it is drawn.</summary>
    public SurveyRenderDto Survey { get; init; } = new();

    /// <summary>The answers to show: saved ones, with prefilled text in place of saved text where the host sent some.</summary>
    public IReadOnlyList<SurveyLaunchAnswerDto> Answers { get; init; } = [];

    /// <summary>Choices of MIS drop downs (Region, Center, Zone, KathaSevak, Pujya Saint), by question ID.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<SurveyExternalOptionDto>> ExternalOptions { get; init; } =
        new Dictionary<int, IReadOnlyList<SurveyExternalOptionDto>>();
}

/// <summary>One answer, as the old answer form stored it.</summary>
public sealed record SurveyLaunchAnswerDto
{
    /// <summary>Question ID.</summary>
    public int QuestionId { get; init; }

    /// <summary>The chosen option (or MIS entity or person); null for a typed answer.</summary>
    public int? ResponseId { get; init; }

    /// <summary>
    /// The typed or encoded answer: text; a date as MM/dd/yyyy; a time as hh:mm AM; several choices as comma-joined
    /// option IDs; a single check box as true or false; a star rating as its number.
    /// </summary>
    public string? Value { get; init; }
}

/// <summary>One choice of a drop down filled from MIS.</summary>
public sealed record SurveyExternalOptionDto
{
    /// <summary>The MIS entity or person ID, saved as the answer's option.</summary>
    public int Value { get; init; }

    /// <summary>Shown to the respondent.</summary>
    public string Label { get; init; } = string.Empty;
}
