namespace GSS.Business.DTOs;

/// <summary>
/// Data for creating a survey sub-type.
/// </summary>
public sealed record CreateSurveySubTypeDto
{
    /// <summary>Survey type the sub-type belongs to; it must be one of the caller's departments' survey types.</summary>
    public int SurveyTypeId { get; init; }

    /// <summary>Name (required, at most 200 characters); unique among the survey type's sub-types.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Description (required, at most 500 characters).</summary>
    public string Description { get; init; } = string.Empty;
}
