namespace GSS.Business.DTOs;

/// <summary>
/// One row of a survey: one to three questions shown side by side.
/// </summary>
public sealed record SurveyLayoutRowDto
{
    /// <summary>Section of the row; omit or null for no section.</summary>
    public int? SectionId { get; init; }

    /// <summary>The row's survey questions (one to three IDs), left to right.</summary>
    public IReadOnlyList<int> SurveyTemplateIds { get; init; } = [];
}
