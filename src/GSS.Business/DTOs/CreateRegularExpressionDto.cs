namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a regular expression.
/// </summary>
public sealed record CreateRegularExpressionDto
{
    /// <summary>Name (required, at most 100 characters); unique among the regular expressions.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description (optional, at most 500 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Pattern (required, at most 500 characters, a valid regular expression).</summary>
    public string Pattern { get; init; } = string.Empty;

    /// <summary>Message shown when an answer does not match (required, at most 500 characters).</summary>
    public string ValidationMessage { get; init; } = string.Empty;

    /// <summary>Translations by language code (gu only); optional.</summary>
    public IReadOnlyDictionary<string, RegularExpressionTranslationDto>? Translations { get; init; }
}
