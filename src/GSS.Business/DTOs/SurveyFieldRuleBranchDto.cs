namespace GSS.Business.DTOs;

/// <summary>
/// One branch of a field rule.
/// </summary>
public sealed record SurveyFieldRuleBranchDto
{
    /// <summary>Unique identifier of the branch.</summary>
    public int SurveyFieldRuleBranchId { get; init; }

    /// <summary><c>ShowSection</c>, <c>HideSection</c>, <c>GoToSection</c> or <c>EndSurvey</c>.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>The section shown, hidden or gone to; null when the survey ends.</summary>
    public int? SectionId { get; init; }

    /// <summary>The section's name; empty when the section was deleted, null when the survey ends.</summary>
    public string? SectionName { get; init; }

    /// <summary>The page shown when the survey ends here; null for the survey's thank-you page.</summary>
    public SurveyRuleEndingDto? Ending { get; init; }
}
