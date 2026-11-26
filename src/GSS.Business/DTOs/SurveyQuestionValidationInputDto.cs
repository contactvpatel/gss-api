namespace GSS.Business.DTOs;

/// <summary>
/// A validation to set on a survey question.
/// </summary>
public sealed record SurveyQuestionValidationInputDto
{
    /// <summary>The regular expression.</summary>
    public int RegularExpressionId { get; init; }

    /// <summary>Message shown when an answer does not match (required, at most 500 characters).</summary>
    public string ValidationMessage { get; init; } = string.Empty;
}
