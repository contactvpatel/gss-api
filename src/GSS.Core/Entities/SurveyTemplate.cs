namespace GSS.Core.Entities;

/// <summary>
/// A question placed on a survey (<c>dbo.SurveyTemplate</c>).
/// </summary>
public class SurveyTemplate : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyTemplateId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyTemplateId;
        set => SurveyTemplateId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>The question.</summary>
    public int QuestionId { get; set; }

    /// <summary>True when an answer is required.</summary>
    public bool IsMandatory { get; set; }

    /// <summary>True while a field rule shows or hides the question.</summary>
    public bool IsConditional { get; set; }

    /// <summary>Position of the question on the survey. Legacy rows may share a value or leave gaps.</summary>
    public int QuestionOrder { get; set; }

    /// <summary>Remarks (a <c>varchar</c> column).</summary>
    public string? Remarks { get; set; }

    /// <summary>Section the question is shown under; null for none.</summary>
    public int? SectionId { get; set; }

    /// <summary>Consecutive questions of a section with the same value share a row; null for a row of its own.</summary>
    public int? LayoutRow { get; set; }
}
