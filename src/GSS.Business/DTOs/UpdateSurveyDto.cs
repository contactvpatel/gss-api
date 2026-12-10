namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a survey's basic information. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateSurveyDto
{
    /// <summary>Name (at most 250 characters).</summary>
    public string? Name { get; init; }

    /// <summary>Description (at most 512 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Department to move the survey to; only a survey without questions or coverage can move.</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Survey sub-type; it must belong to a survey type of the survey's department.</summary>
    public int? SurveySubTypeId { get; init; }

    /// <summary>Assignment type code.</summary>
    public int? SurveyAssignmentTypeId { get; init; }

    /// <summary>Anonymity code.</summary>
    public int? SurveyAnonymousTypeId { get; init; }

    /// <summary>True to keep answers to removed questions in data dumps.</summary>
    public bool? AllowDeletedQuestionResponseInDataDump { get; init; }

    /// <summary>True to show one section at a time, with Back and Next; false to show every section on one page.</summary>
    public bool? ShowSectionsAsSteps { get; init; }

    /// <summary>True to show every question's text beside its answer; false to show it above the answer.</summary>
    public bool? ShowQuestionsSideBySide { get; init; }
}
