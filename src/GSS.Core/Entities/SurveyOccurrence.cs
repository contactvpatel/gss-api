namespace GSS.Core.Entities;

/// <summary>
/// One date an assignment is to be reported on (<c>dbo.SurveyOccurrence</c>).
/// </summary>
public class SurveyOccurrence : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyOccurrenceId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyOccurrenceId;
        set => SurveyOccurrenceId = value;
    }

    /// <summary>The assignment.</summary>
    public int SurveyAssignmentId { get; set; }

    /// <summary>Last day reported on (a date).</summary>
    public DateTime SurveyEndDate { get; set; }

    /// <summary>Day the report is due (a date).</summary>
    public DateTime SurveyDueDate { get; set; }

    /// <summary>When the report was submitted; written by the survey-taking application.</summary>
    public DateTime? SurveySubmittedDate { get; set; }
}
