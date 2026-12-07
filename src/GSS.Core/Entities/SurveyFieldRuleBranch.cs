namespace GSS.Core.Entities;

/// <summary>
/// What a field rule does to sections or to the way through the survey (<c>dbo.SurveyFieldRuleBranch</c>): show or hide
/// a section, go to a later section, or end the survey. The legacy app never reads it.
/// </summary>
public class SurveyFieldRuleBranch : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyFieldRuleBranchId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyFieldRuleBranchId;
        set => SurveyFieldRuleBranchId = value;
    }

    /// <summary>The rule.</summary>
    public int SurveyFieldRuleId { get; set; }

    /// <summary><c>ShowSection</c>, <c>HideSection</c>, <c>GoToSection</c> or <c>EndSurvey</c>.</summary>
    public string BranchType { get; set; } = string.Empty;

    /// <summary>The section shown, hidden or gone to; null when the survey ends.</summary>
    public int? SectionId { get; set; }

    /// <summary>The ending page of an <c>EndSurvey</c> branch as JSON; null for the survey's own thank-you page.</summary>
    public string? EndingJson { get; set; }
}
