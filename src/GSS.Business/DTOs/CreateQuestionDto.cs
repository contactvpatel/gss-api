namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a question.
/// </summary>
public sealed record CreateQuestionDto
{
    /// <summary>Question text (required, at most 512 characters); unique among the department's questions of the same type.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Question type ID, from the question types list.</summary>
    public int QuestionTypeId { get; init; }

    /// <summary>Owning department; it must be one of the caller's departments.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (only <c>gu</c> is supported); omit or leave empty for none.</summary>
    public IReadOnlyDictionary<string, QuestionTranslationDto>? Translations { get; init; }

    /// <summary>Options of the question's type (decimal places, currency, consent terms); omit for none.</summary>
    public QuestionSettingsDto? Settings { get; init; }
}
