namespace GSS.Business.DTOs;

/// <summary>
/// A question on a survey, with its settings and place in the layout.
/// </summary>
public sealed record SurveyQuestionDto
{
    /// <summary>Unique identifier of the question on this survey.</summary>
    public int SurveyTemplateId { get; init; }

    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The question text in other languages, by language code (gu); null when it has none.</summary>
    public IReadOnlyDictionary<string, QuestionTranslationDto>? Translations { get; init; }

    /// <summary>Question type code.</summary>
    public int QuestionTypeId { get; init; }

    /// <summary>Question type name.</summary>
    public string QuestionTypeName { get; init; } = string.Empty;

    /// <summary>Options of the question's type (decimal places, currency, consent terms); null when it has none.</summary>
    public QuestionSettingsDto? Settings { get; init; }

    /// <summary>True when an answer is required.</summary>
    public bool IsMandatory { get; init; }

    /// <summary>Section the question is shown under; null for none.</summary>
    public int? SectionId { get; init; }

    /// <summary>Remarks.</summary>
    public string? Remarks { get; init; }

    /// <summary>Row on the survey, starting at 1; questions with the same row are shown side by side.</summary>
    public int Row { get; init; }

    /// <summary>Answer options, in display order.</summary>
    public IReadOnlyList<SurveyResponseOptionDto> Responses { get; init; } = [];

    /// <summary>Validations of the answer.</summary>
    public IReadOnlyList<SurveyQuestionValidationDto> Validations { get; init; } = [];
}
