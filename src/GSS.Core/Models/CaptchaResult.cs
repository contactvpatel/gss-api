namespace GSS.Core.Models;

/// <summary>The CAPTCHA provider's verdict on one token.</summary>
public enum CaptchaResult
{
    /// <summary>The provider accepted the token.</summary>
    Passed = 0,

    /// <summary>The provider refused the token (wrong, expired or already used): the respondent may try again.</summary>
    Failed = 1,

    /// <summary>No verdict: the provider could not be reached, did not answer in time or answered something unreadable.</summary>
    Unavailable = 2
}
