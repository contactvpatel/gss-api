namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a survey. A new survey is inactive.
/// </summary>
public sealed record CreateSurveyDto
{
    /// <summary>Name (required, at most 250 characters).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description (required, at most 512 characters).</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Department that owns the survey; one of the caller's departments.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Survey sub-type; it must belong to a survey type of the department.</summary>
    public int SurveySubTypeId { get; init; }

    /// <summary>Assignment type code.</summary>
    public int SurveyAssignmentTypeId { get; init; }

    /// <summary>Anonymity code.</summary>
    public int SurveyAnonymousTypeId { get; init; }

    /// <summary>True to keep answers to removed questions in data dumps.</summary>
    public bool AllowDeletedQuestionResponseInDataDump { get; init; }

    /// <summary>True to show one section at a time, with Back and Next; false (the default) to show every section on one page.</summary>
    public bool ShowSectionsAsSteps { get; init; }

    /// <summary>True to show every question's text beside its answer; false (the default) to show it above the answer.</summary>
    public bool ShowQuestionsSideBySide { get; init; }
}
