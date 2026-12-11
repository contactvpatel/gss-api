using GSS.Core.Models;

namespace GSS.Core.Interfaces.Services;

/// <summary>
/// Checks a CAPTCHA token from the browser widget with the provider, server side. Never called inside a Unit of Work.
/// </summary>
public interface ICaptchaVerifier
{
    /// <summary>
    /// The provider's verdict on <paramref name="captchaToken"/>, sent with the respondent's IP when known. An outage is
    /// <see cref="CaptchaResult.Unavailable"/>, never an exception, so callers fail closed.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="captchaToken"/> is blank.</exception>
    Task<CaptchaResult> VerifyAsync(string captchaToken, string? clientIp, CancellationToken cancellationToken);
}
