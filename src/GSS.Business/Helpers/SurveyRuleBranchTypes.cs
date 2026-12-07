namespace GSS.Business.Helpers;

/// <summary>
/// What a field rule's branch does (<c>SurveyFieldRuleBranch.BranchType</c>). Unlike question actions these are not
/// <c>dbo.Code</c> rows, so the legacy app's rule form never offers them.
/// </summary>
public static class SurveyRuleBranchTypes
{
    /// <summary>The section is hidden until the rule matches.</summary>
    public const string ShowSection = "ShowSection";

    /// <summary>The section is hidden while the rule matches.</summary>
    public const string HideSection = "HideSection";

    /// <summary>When the rule matches, the survey goes on at a later section, skipping the sections between.</summary>
    public const string GoToSection = "GoToSection";

    /// <summary>When the rule matches, the survey ends: the sections after are skipped and the ending page follows.</summary>
    public const string EndSurvey = "EndSurvey";

    /// <summary>Every type.</summary>
    public static readonly IReadOnlyList<string> All = [ShowSection, HideSection, GoToSection, EndSurvey];

    /// <summary>True when the type moves through the survey (go to a section or end it): one per rule.</summary>
    public static bool IsJump(string type)
    {
        return type is GoToSection or EndSurvey;
    }
}
