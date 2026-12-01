namespace GSS.Business.DTOs;

/// <summary>
/// An old survey URL, as the survey page received it, to open the survey from.
/// </summary>
public sealed record CreateLegacySurveyLaunchDto
{
    /// <summary>Survey ID: the URL's last path segment.</summary>
    public int SurveyId { get; init; }

    /// <summary><c>plain</c> for an EMS link (a readable query), <c>encrypted</c> for an ERS link (the whole query encrypted).</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>The URL's query string exactly as received, without the leading question mark.</summary>
    public string Query { get; init; } = string.Empty;
}
