namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a regular expression. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateRegularExpressionDto
{
    /// <summary>Name (at most 100 characters); unique among the regular expressions.</summary>
    public string? Name { get; init; }

    /// <summary>Description (at most 500 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Pattern (at most 500 characters, a valid regular expression).</summary>
    public string? Pattern { get; init; }

    /// <summary>Message shown when an answer does not match (at most 500 characters).</summary>
    public string? ValidationMessage { get; init; }

    /// <summary>Translations by language code (gu only); null keeps the current ones, an empty object removes them.</summary>
    public IReadOnlyDictionary<string, RegularExpressionTranslationDto>? Translations { get; init; }
}
