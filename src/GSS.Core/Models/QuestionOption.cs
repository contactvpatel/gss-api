namespace GSS.Core.Models;

/// <summary>An answer option of a question: an active response linked to it.</summary>
public sealed class QuestionOption
{
    /// <summary>The question.</summary>
    public int QuestionId { get; init; }

    /// <summary>The response.</summary>
    public int ResponseId { get; init; }

    /// <summary>Response text.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Position among the question's options.</summary>
    public int DisplayOrder { get; init; }

    /// <summary>The response's translations as stored (legacy JSON); null when none.</summary>
    public string? LanguageMetadata { get; init; }
}
