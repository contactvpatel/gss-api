namespace GSS.Business.DTOs;

/// <summary>
/// A regular expression.
/// </summary>
public sealed record RegularExpressionDto
{
    /// <summary>Unique identifier of the regular expression.</summary>
    public int RegularExpressionId { get; init; }

    /// <summary>Name of the regular expression.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description of the regular expression.</summary>
    public string? Description { get; init; }

    /// <summary>The pattern answers are matched against.</summary>
    public string Pattern { get; init; } = string.Empty;

    /// <summary>Message shown when an answer does not match the pattern.</summary>
    public string ValidationMessage { get; init; } = string.Empty;

    /// <summary>Translations by language code (gu); null when it has none.</summary>
    public IReadOnlyDictionary<string, RegularExpressionTranslationDto>? Translations { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
