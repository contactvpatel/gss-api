namespace GSS.Business.DTOs;

/// <summary>
/// A question's text in one language.
/// </summary>
public sealed record QuestionTranslationDto
{
    /// <summary>Question text in the language (required, at most 512 characters).</summary>
    public string Name { get; init; } = string.Empty;
}
