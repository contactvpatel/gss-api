namespace GSS.Core.Entities;

/// <summary>
/// A field rule of a survey (<c>dbo.SurveyFieldRule</c>): conditions that show or hide questions.
/// </summary>
public class SurveyFieldRule : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyFieldRuleId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyFieldRuleId;
        set => SurveyFieldRuleId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>Name (a <c>varchar</c> column).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether any or all conditions must match: a <c>dbo.Code</c> ID of the <c>LogicalOperatorId</c> code group.</summary>
    public int LogicalOperatorId { get; set; }

    /// <summary>False when the rule is switched off: kept, but not applied.</summary>
    public bool IsActive { get; set; } = true;
}
