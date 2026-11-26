namespace GSS.Business.DTOs;

/// <summary>
/// The whole question layout of a survey, first row to last.
/// </summary>
public sealed record SurveyLayoutDto
{
    /// <summary>Every row, in the order shown. Rows of one section follow each other.</summary>
    public IReadOnlyList<SurveyLayoutRowDto> Rows { get; init; } = [];
}
