namespace GSS.Core.Models;

/// <summary>A live survey that uses a record surveys can share, such as a question, a section or a survey type.</summary>
public sealed class SurveyUsage
{
    /// <summary>The ID of the record used.</summary>
    public int UsedId { get; init; }

    /// <summary>The survey.</summary>
    public int SurveyId { get; init; }

    /// <summary>The survey's name.</summary>
    public string SurveyName { get; init; } = string.Empty;

    /// <summary>The department that owns the survey.</summary>
    public int DepartmentId { get; init; }

    /// <summary>True when the survey is published.</summary>
    public bool IsActive { get; init; }
}
