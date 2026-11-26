namespace GSS.Business.DTOs;

/// <summary>
/// A question of the question bank that is not on the survey yet.
/// </summary>
public sealed record AvailableQuestionDto
{
    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>Question text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Question type code.</summary>
    public int QuestionTypeId { get; init; }

    /// <summary>Question type name.</summary>
    public string QuestionTypeName { get; init; } = string.Empty;

    /// <summary>Answer options, in display order.</summary>
    public IReadOnlyList<SurveyResponseOptionDto> Responses { get; init; } = [];
}
