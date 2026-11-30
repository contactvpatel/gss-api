namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a section.
/// </summary>
public sealed record CreateSectionDto
{
    /// <summary>Name (required, at most 250 characters); unique among the department's sections.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description (optional, at most 1000 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Owning department; it must be one of the caller's departments.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (gu only); optional.</summary>
    public IReadOnlyDictionary<string, SectionTranslationDto>? Translations { get; init; }
}
