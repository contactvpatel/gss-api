namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a section. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateSectionDto
{
    /// <summary>Name (at most 250 characters); unique among the department's sections.</summary>
    public string? Name { get; init; }

    /// <summary>Description (at most 1000 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Department to move the section to; it must be one of the caller's departments.</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Translations by language code (gu only); null keeps the current ones, an empty object removes them.</summary>
    public IReadOnlyDictionary<string, SectionTranslationDto>? Translations { get; init; }
}
