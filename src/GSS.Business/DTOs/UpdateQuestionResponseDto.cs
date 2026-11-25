namespace GSS.Business.DTOs;

/// <summary>
/// Data for replacing the answer options of a question.
/// </summary>
public sealed record UpdateQuestionResponseDto
{
    /// <summary>The complete list of responses, in display order. Responses left out are unassigned.</summary>
    public IReadOnlyList<int> ResponseIds { get; init; } = [];
}
