namespace GSS.Core.Entities;

/// <summary>
/// A survey (<c>dbo.Survey</c>), owned by one department.
/// </summary>
public class Survey : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyId;
        set => SurveyId = value;
    }

    /// <summary>Name. Not unique.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Survey sub-type.</summary>
    public int SurveySubTypeId { get; set; }

    /// <summary>Owning department (an MIS department ID).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Assignment type: a <c>dbo.Code</c> ID of the <c>SurveyAssignmentTypeId</c> code group.</summary>
    public int SurveyAssignmentTypeId { get; set; }

    /// <summary>Anonymity: a <c>dbo.Code</c> ID of the <c>SurveyAnonymousTypeId</c> code group.</summary>
    public int SurveyAnonymousTypeId { get; set; }

    /// <summary>False for a draft or a switched-off survey.</summary>
    public bool IsActive { get; set; }

    /// <summary>True when the survey is translated.</summary>
    public bool EnableMultiLanguage { get; set; }

    /// <summary>Primary language: a <c>dbo.Code</c> ID of the <c>PrimaryLanguageId</c> code group.</summary>
    public int? PrimaryLanguageId { get; set; }

    /// <summary>Translations as JSON (legacy format); null when none.</summary>
    public string? LanguageMetadata { get; set; }

    /// <summary>True when answers to removed questions stay in data dumps.</summary>
    public bool AllowDeletedQuestionResponseInDataDump { get; set; }

    /// <summary>True to show one section at a time with Back and Next; false to show every section on one page.</summary>
    public bool ShowSectionsAsSteps { get; set; }

    /// <summary>True to show each question's text beside its answer, for every question; false to show it above.</summary>
    public bool ShowQuestionsSideBySide { get; set; }

    /// <summary>Survey type of the sub-type. Read-only: filled by joined reads, never written.</summary>
    public int? SurveyTypeId { get; set; }

    /// <summary>Name of the sub-type. Read-only: filled by joined reads, never written.</summary>
    public string? SurveySubTypeName { get; set; }

    /// <summary>Name of the assignment type. Read-only: filled by joined reads, never written.</summary>
    public string? AssignmentTypeName { get; set; }

    /// <summary>True when the survey has any share link that is not deleted, in any state. Read-only: filled by joined reads, never written.</summary>
    public bool HasShareLinks { get; set; }
}
