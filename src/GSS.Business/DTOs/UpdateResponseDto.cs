namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a response. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateResponseDto
{
    /// <summary>Text (at most 512 characters); unique among the department's responses.</summary>
    public string? Name { get; init; }

    /// <summary>Department to move the response to; it must be one of the caller's departments.</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Translations by language code (only <c>gu</c> is supported). Omitted or null keeps the current ones; an empty object removes them.</summary>
    public IReadOnlyDictionary<string, ResponseTranslationDto>? Translations { get; init; }
}
