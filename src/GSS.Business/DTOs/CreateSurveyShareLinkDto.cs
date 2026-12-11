namespace GSS.Business.DTOs;

/// <summary>
/// Data for making a share link.
/// </summary>
public sealed record CreateSurveyShareLinkDto
{
    /// <summary>Who may answer: Sso (signed in) or Public (anyone with the link, after a CAPTCHA).</summary>
    public string AccessMode { get; init; } = string.Empty;

    /// <summary>Name for managers (required, at most 100 characters).</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>New responses are accepted from this time (UTC); leave out for no start.</summary>
    public DateTime? OpensAt { get; init; }

    /// <summary>New responses are accepted until this time (UTC), later than the start; leave out for no end.</summary>
    public DateTime? ClosesAt { get; init; }

    /// <summary>Most responses the link accepts (at least 1); leave out for no limit.</summary>
    public int? MaxResponses { get; init; }
}
