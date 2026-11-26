namespace GSS.Core.Entities;

/// <summary>
/// A validation of a survey question (<c>dbo.SurveyTemplateRegularExpression</c>): a regular expression and the message
/// shown when an answer does not match it.
/// </summary>
public class SurveyTemplateRegularExpression : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyTemplateRegularExpressionId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyTemplateRegularExpressionId;
        set => SurveyTemplateRegularExpressionId = value;
    }

    /// <summary>The survey question.</summary>
    public int SurveyTemplateId { get; set; }

    /// <summary>The regular expression.</summary>
    public int RegularExpressionId { get; set; }

    /// <summary>Message shown when an answer does not match.</summary>
    public string ValidationMessage { get; set; } = string.Empty;
}
