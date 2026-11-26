namespace GSS.Business.DTOs;

/// <summary>
/// The settings of a survey question; they replace the current ones.
/// </summary>
public sealed record UpdateSurveyQuestionDto
{
    /// <summary>True when an answer is required (must be sent).</summary>
    public bool? IsMandatory { get; init; }

    /// <summary>Remarks (at most 250 characters); null removes them.</summary>
    public string? Remarks { get; init; }

    /// <summary>Every validation of the question (must be sent; an empty list removes them all).</summary>
    public IReadOnlyList<SurveyQuestionValidationInputDto>? Validations { get; init; }
}
