namespace GSS.Core.Entities;

/// <summary>
/// One action of a field rule (<c>dbo.SurveyFieldRuleAction</c>): a question shown or hidden.
/// </summary>
public class SurveyFieldRuleAction : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyFieldRuleActionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyFieldRuleActionId;
        set => SurveyFieldRuleActionId = value;
    }

    /// <summary>The rule.</summary>
    public int SurveyFieldRuleId { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>ActionId</c> code group.</summary>
    public int ActionId { get; set; }

    /// <summary>The question shown or hidden.</summary>
    public int QuestionId { get; set; }
}
