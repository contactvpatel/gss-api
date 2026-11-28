namespace GSS.Core.Models;

/// <summary>A survey a question is on: neither the survey nor its survey question is deleted.</summary>
public sealed class QuestionSurveyUsage
{
    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>The survey.</summary>
    public int SurveyId { get; init; }

    /// <summary>The survey's name.</summary>
    public string SurveyName { get; init; } = string.Empty;

    /// <summary>The department that owns the survey.</summary>
    public int DepartmentId { get; init; }

    /// <summary>True when the survey is published.</summary>
    public bool IsActive { get; init; }
}
