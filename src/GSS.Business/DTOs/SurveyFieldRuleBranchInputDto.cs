namespace GSS.Business.DTOs;

/// <summary>
/// One branch of a field rule: a section to show, hide or go to, or the end of the survey.
/// </summary>
public sealed record SurveyFieldRuleBranchInputDto
{
    /// <summary><c>ShowSection</c>, <c>HideSection</c>, <c>GoToSection</c> or <c>EndSurvey</c>.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>A section on the survey; none when the survey ends.</summary>
    public int? SectionId { get; init; }

    /// <summary>The page shown when the survey ends here; none for the survey's thank-you page. Only for <c>EndSurvey</c>.</summary>
    public SurveyRuleEndingDto? Ending { get; init; }
}
