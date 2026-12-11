using System.ComponentModel.DataAnnotations;
using GSS.Util.Validation;

namespace GSS.Util.Models;

/// <summary>The CAPTCHA that public share links ask for before opening (Cloudflare Turnstile).</summary>
public class CaptchaOptions
{
    /// <summary>The provider's server-side verify endpoint: HTTPS to an external host.</summary>
    [Required]
    [ExternalHttpsUrl]
    public string VerifyUrl { get; set; } = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    /// <summary>The public site key the browser widget is drawn with; sent to respondents with a public link.</summary>
    [Required]
    public string SiteKey { get; set; } = string.Empty;

    /// <summary>The secret the API verifies tokens with. Set through the environment only (<c>Captcha__SecretKey</c>).</summary>
    [Required]
    public string SecretKey { get; set; } = string.Empty;
}
