namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a question. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateQuestionDto
{
    /// <summary>Question text (at most 512 characters); unique among the department's questions of the same type.</summary>
    public string? Name { get; init; }

    /// <summary>Question type ID, from the question types list.</summary>
    public int? QuestionTypeId { get; init; }

    /// <summary>Department to move the question to; it must be one of the caller's departments.</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Translations by language code (only <c>gu</c> is supported). Omitted or null keeps the current ones; an empty object removes them.</summary>
    public IReadOnlyDictionary<string, QuestionTranslationDto>? Translations { get; init; }

    /// <summary>Options of the question's type. Omitted or null keeps the current ones; an empty object removes them.</summary>
    public QuestionSettingsDto? Settings { get; init; }
}
