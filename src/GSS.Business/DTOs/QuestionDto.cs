namespace GSS.Business.DTOs;

/// <summary>
/// A question.
/// </summary>
public sealed record QuestionDto
{
    /// <summary>Unique identifier of the question.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Question type ID; the names come from the question types list.</summary>
    public int QuestionTypeId { get; init; }

    /// <summary>Department that owns the question.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (e.g. <c>gu</c>); null when the question has none.</summary>
    public IReadOnlyDictionary<string, QuestionTranslationDto>? Translations { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
