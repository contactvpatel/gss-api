namespace GSS.Business.DTOs;

/// <summary>
/// The answer options of one question, in display order.
/// </summary>
public sealed record QuestionResponseDto
{
    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>The question's text.</summary>
    public string Question { get; init; } = string.Empty;

    /// <summary>The question type's name, e.g. Drop Down.</summary>
    public string QuestionType { get; init; } = string.Empty;

    /// <summary>The department that owns the question.</summary>
    public int DepartmentId { get; init; }

    /// <summary>IDs of the assigned responses, first to last as they are shown.</summary>
    public IReadOnlyList<int> ResponseIds { get; init; } = [];

    /// <summary>The names of the assigned responses, in the same order as the IDs.</summary>
    public IReadOnlyList<string> ResponseNames { get; init; } = [];
}
