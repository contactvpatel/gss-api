namespace GSS.Business.DTOs;

/// <summary>
/// Questions to add to a survey from the question bank.
/// </summary>
public sealed record AddSurveyQuestionsDto
{
    /// <summary>Questions to add, in order (1 to 1000, no repeats).</summary>
    public IReadOnlyList<int> QuestionIds { get; init; } = [];

    /// <summary>Section to add them under; omit or null for no section.</summary>
    public int? SectionId { get; init; }
}
