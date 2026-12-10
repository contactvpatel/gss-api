namespace GSS.Core.Models;

/// <summary>A question as a survey shows it: its text, type and department.</summary>
public sealed class SurveyQuestionInfo
{
    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Question type code ID.</summary>
    public int QuestionTypeId { get; init; }

    /// <summary>Question type name; empty when the type code is unknown.</summary>
    public string QuestionTypeName { get; init; } = string.Empty;

    /// <summary>Owning department.</summary>
    public int DepartmentId { get; init; }

    /// <summary>True when the question was soft-deleted.</summary>
    public bool IsDeleted { get; init; }

    /// <summary>The question's translations as stored (legacy JSON); null when none.</summary>
    public string? LanguageMetadata { get; init; }

    /// <summary>Options of the question's type as stored (JSON); null when none.</summary>
    public string? Settings { get; init; }
}
