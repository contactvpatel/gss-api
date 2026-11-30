namespace GSS.Business.DTOs;

/// <summary>
/// A section.
/// </summary>
public sealed record SectionDto
{
    /// <summary>Unique identifier of the section.</summary>
    public int SectionId { get; init; }

    /// <summary>Name of the section.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description of the section.</summary>
    public string? Description { get; init; }

    /// <summary>Department that owns the section.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (gu); null when it has none.</summary>
    public IReadOnlyDictionary<string, SectionTranslationDto>? Translations { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
