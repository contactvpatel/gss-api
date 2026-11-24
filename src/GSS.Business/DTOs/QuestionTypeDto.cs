namespace GSS.Business.DTOs;

/// <summary>
/// A question type.
/// </summary>
public sealed record QuestionTypeDto
{
    /// <summary>Question type ID, sent as <c>questionTypeId</c> when saving a question.</summary>
    public int CodeId { get; init; }

    /// <summary>Display name of the question type.</summary>
    public string Name { get; init; } = string.Empty;
}
