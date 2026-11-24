namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a survey type. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateSurveyTypeDto
{
    /// <summary>Name (at most 250 characters); unique among the department's survey types.</summary>
    public string? Name { get; init; }

    /// <summary>Description (at most 250 characters).</summary>
    public string? Description { get; init; }

    /// <summary>Department to move the survey type to; it must be one of the caller's departments.</summary>
    public int? DepartmentId { get; init; }
}
