namespace GSS.Business.DTOs;

/// <summary>
/// A section's text in another language.
/// </summary>
public sealed record SectionTranslationDto
{
    /// <summary>Section name in the language (required, at most 250 characters).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Section description in the language (optional, at most 1000 characters).</summary>
    public string? Description { get; init; }
}
