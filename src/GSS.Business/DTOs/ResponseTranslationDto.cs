namespace GSS.Business.DTOs;

/// <summary>
/// A response's text in one language.
/// </summary>
public sealed record ResponseTranslationDto
{
    /// <summary>Response text in the language (required, at most 512 characters).</summary>
    public string Name { get; init; } = string.Empty;
}
