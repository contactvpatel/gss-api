namespace GSS.Business.DTOs;

/// <summary>
/// Data for assigning answer options to a question that has none yet.
/// </summary>
public sealed record CreateQuestionResponseDto
{
    /// <summary>The question; it must belong to one of the caller's departments and have an option-based type.</summary>
    public int QuestionId { get; init; }

    /// <summary>Responses to assign, in display order. Each must be an active response of the question's department; no repeats.</summary>
    public IReadOnlyList<int> ResponseIds { get; init; } = [];
}
