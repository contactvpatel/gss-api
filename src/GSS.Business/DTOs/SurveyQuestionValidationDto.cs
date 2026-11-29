namespace GSS.Business.DTOs;

/// <summary>
/// A validation of a survey question.
/// </summary>
public sealed record SurveyQuestionValidationDto
{
    /// <summary>Unique identifier of the validation.</summary>
    public int SurveyTemplateRegularExpressionId { get; init; }

    /// <summary>The regular expression.</summary>
    public int RegularExpressionId { get; init; }

    /// <summary>Name of the regular expression; empty when it was deleted.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The pattern an answer must match (.NET regular expression syntax); empty when the expression was deleted.</summary>
    public string Pattern { get; init; } = string.Empty;

    /// <summary>Message shown when an answer does not match.</summary>
    public string ValidationMessage { get; init; } = string.Empty;
}
