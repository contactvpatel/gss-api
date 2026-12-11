namespace GSS.Business.DTOs;

/// <summary>
/// A share link as managers see it.
/// </summary>
public sealed record SurveyShareLinkDto
{
    /// <summary>Link ID.</summary>
    public int ShareLinkId { get; init; }

    /// <summary>Who may answer: Sso (signed in) or Public (anyone with the link, after a CAPTCHA). Fixed when the link is made.</summary>
    public string AccessMode { get; init; } = string.Empty;

    /// <summary>Name for managers.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>The link's address, shown when the links are listed; always null in the response to creating a link, and null when it can no longer be shown (the key that protected it was retired).</summary>
    public string? Url { get; init; }

    /// <summary>New responses are accepted from this time (UTC); null for no start.</summary>
    public DateTime? OpensAt { get; init; }

    /// <summary>New responses are accepted until this time (UTC); null for no end.</summary>
    public DateTime? ClosesAt { get; init; }

    /// <summary>Most responses the link accepts; null for no limit.</summary>
    public int? MaxResponses { get; init; }

    /// <summary>Responses made through the link so far.</summary>
    public int ResponseCount { get; init; }

    /// <summary>False when the link is revoked.</summary>
    public bool IsActive { get; init; }
}
