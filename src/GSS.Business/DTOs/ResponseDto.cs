namespace GSS.Business.DTOs;

/// <summary>
/// A response (an answer option text).
/// </summary>
public sealed record ResponseDto
{
    /// <summary>Unique identifier of the response.</summary>
    public int ResponseId { get; init; }

    /// <summary>Text of the response.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Department that owns the response.</summary>
    public int DepartmentId { get; init; }

    /// <summary>Translations by language code (e.g. <c>gu</c>); null when the response has none.</summary>
    public IReadOnlyDictionary<string, ResponseTranslationDto>? Translations { get; init; }

    /// <summary>When the record was last changed (UTC).</summary>
    public DateTime LastUpdated { get; init; }
}
