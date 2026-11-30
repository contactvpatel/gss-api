namespace GSS.Business.DTOs;

/// <summary>
/// A regular expression's validation message in another language.
/// </summary>
public sealed record RegularExpressionTranslationDto
{
    /// <summary>Message shown when an answer does not match, in the language (required, at most 500 characters).</summary>
    public string ValidationMessage { get; init; } = string.Empty;
}
