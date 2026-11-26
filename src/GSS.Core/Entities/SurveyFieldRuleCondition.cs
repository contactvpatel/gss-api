namespace GSS.Core.Entities;

/// <summary>
/// One condition of a field rule (<c>dbo.SurveyFieldRuleCondition</c>): an answer to compare.
/// </summary>
public class SurveyFieldRuleCondition : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyFieldRuleConditionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyFieldRuleConditionId;
        set => SurveyFieldRuleConditionId = value;
    }

    /// <summary>The rule.</summary>
    public int SurveyFieldRuleId { get; set; }

    /// <summary>The question whose answer is compared.</summary>
    public int QuestionId { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>ComparisonOperatorId</c> code group.</summary>
    public int ComparisonOperatorId { get; set; }

    /// <summary>The response compared with, for a question with responses.</summary>
    public int? ResponseId { get; set; }

    /// <summary>The value compared with, for a question without responses (a <c>varchar</c> column).</summary>
    public string? ResponseValue { get; set; }
}
