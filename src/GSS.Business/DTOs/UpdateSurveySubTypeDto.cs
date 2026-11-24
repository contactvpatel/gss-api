namespace GSS.Business.DTOs;

/// <summary>
/// Data for updating a survey sub-type. Null or omitted fields keep their current value.
/// </summary>
public sealed record UpdateSurveySubTypeDto
{
    /// <summary>Survey type to move the sub-type to; it must be one of the caller's departments' survey types.</summary>
    public int? SurveyTypeId { get; init; }

    /// <summary>Name (at most 200 characters); unique among the survey type's sub-types.</summary>
    public string? Name { get; init; }

    /// <summary>Description (at most 500 characters).</summary>
    public string? Description { get; init; }
}
