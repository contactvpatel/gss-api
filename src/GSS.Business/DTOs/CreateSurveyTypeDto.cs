namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a survey type.
/// </summary>
public sealed record CreateSurveyTypeDto
{
    /// <summary>Name (required, at most 250 characters); unique among the department's survey types.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description (optional, at most 250 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Owning department; it must be one of the caller's departments.</summary>
    public int DepartmentId { get; init; }
}
