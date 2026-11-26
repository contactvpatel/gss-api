namespace GSS.Business.DTOs;

/// <summary>
/// An answer option of a question.
/// </summary>
public sealed record SurveyResponseOptionDto
{
    /// <summary>The response.</summary>
    public int ResponseId { get; init; }

    /// <summary>Response text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Position among the question's options.</summary>
    public int DisplayOrder { get; init; }
}
