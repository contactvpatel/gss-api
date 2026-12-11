namespace GSS.Business.DTOs;

/// <summary>
/// What anyone holding a share link sees before answering: no questions.
/// </summary>
public sealed record ShareLinkInfoDto
{
    /// <summary>The survey's name.</summary>
    public string SurveyName { get; init; } = string.Empty;

    /// <summary>Who may answer: Sso (sign in first) or Public (anyone with the link, after a CAPTCHA).</summary>
    public string AccessMode { get; init; } = string.Empty;

    /// <summary>Open, NotYetOpen, Closed or Full. Someone who already answered through a signed-in link can still change the answers whatever the state.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>The CAPTCHA site key a public link's page needs; null for signed-in links.</summary>
    public string? CaptchaSiteKey { get; init; }
}
