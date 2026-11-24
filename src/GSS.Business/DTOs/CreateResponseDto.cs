namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a response.
/// </summary>
public sealed record CreateResponseDto
{
    /// <summary>Text (required, at most 512 characters); unique among the department's responses.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Owning department; it must be one of the caller's departments.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (only <c>gu</c> is supported); omit or leave empty for none.</summary>
    public IReadOnlyDictionary<string, ResponseTranslationDto>? Translations { get; init; }
}
