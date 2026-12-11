namespace GSS.Business.DTOs;

/// <summary>
/// Opens a public share link: the CAPTCHA the respondent solved on the link's page.
/// </summary>
public sealed record OpenPublicShareLinkDto
{
    /// <summary>The token the CAPTCHA widget gave the page. Each token can be used once.</summary>
    public string CaptchaToken { get; init; } = string.Empty;
}
