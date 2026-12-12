namespace GSS.Business.DTOs;

/// <summary>
/// A survey's basic information.
/// </summary>
public sealed record SurveyDto
{
    /// <summary>Unique identifier of the survey.</summary>
    public int SurveyId { get; init; }

    /// <summary>Name of the survey.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description of the survey.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Department that owns the survey.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Survey sub-type.</summary>
    public int SurveySubTypeId { get; init; }

    /// <summary>Survey type of the sub-type; set when listing or reading a survey.</summary>
    public int? SurveyTypeId { get; init; }

    /// <summary>Name of the sub-type; set when listing or reading a survey.</summary>
    public string? SurveySubTypeName { get; init; }

    /// <summary>Assignment type code.</summary>
    public int SurveyAssignmentTypeId { get; init; }

    /// <summary>Name of the assignment type; set when listing or reading a survey.</summary>
    public string? AssignmentTypeName { get; init; }

    /// <summary>True when the survey has any share link, whether open, closed, expired or revoked; set when listing or reading a survey.</summary>
    public bool HasShareLinks { get; init; }

    /// <summary>Anonymity code.</summary>
    public int SurveyAnonymousTypeId { get; init; }

    /// <summary>False for a draft or a switched-off survey.</summary>
    public bool IsActive { get; init; }

    /// <summary>True when answers to removed questions stay in data dumps.</summary>
    public bool AllowDeletedQuestionResponseInDataDump { get; init; }

    /// <summary>True when the survey shows one section at a time, with Back and Next; false when it shows every section on one page.</summary>
    public bool ShowSectionsAsSteps { get; init; }

    /// <summary>True when every question shows its text beside its answer; false when the text is above the answer.</summary>
    public bool ShowQuestionsSideBySide { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
