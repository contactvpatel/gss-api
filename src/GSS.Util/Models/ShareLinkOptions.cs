using System.ComponentModel.DataAnnotations;
using GSS.Util.Validation;

namespace GSS.Util.Models;

/// <summary>Settings of survey share links (public and signed-in links to a survey).</summary>
public class ShareLinkOptions : IValidatableObject
{
    /// <summary>
    /// AES-256 keys that protect stored tokens, by version, each Base64 of 32 bytes. Set through the environment only
    /// (<c>ShareLinks__TokenKeys__1</c>); a tracked file never holds one.
    /// </summary>
    public Dictionary<byte, string> TokenKeys { get; set; } = [];

    /// <summary>The key version new links are encrypted with.</summary>
    public byte TokenKeyVersion { get; set; }

    /// <summary>
    /// The base URL of the survey UI, where a link's URL points. Blank, or HTTPS to an external host; Development and
    /// Testing also accept a local URL (checked by <c>ShareLinkOptionsValidator</c>, which needs the environment).
    /// </summary>
    public string UiBaseUrl { get; set; } = string.Empty;

    /// <summary>How long a launch made through a signed-in link lasts.</summary>
    public TimeSpan SignedInLaunchLifetime { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// How long a launch made through a public link lasts: the time to read and fill in the form after the CAPTCHA.
    /// </summary>
    public TimeSpan PublicLaunchLifetime { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// Time between passes that re-encrypt tokens made with an older key (a pass also runs once at startup).
    /// </summary>
    public TimeSpan TokenRotationInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Checks the keys and the lifetimes.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TokenKeyVersion < 1)
        {
            // Version 0 is what a new link's placeholder cipher carries until the same transaction replaces it.
            yield return new ValidationResult(
                "ShareLinks:TokenKeyVersion must be at least 1.", [nameof(TokenKeyVersion)]);
        }

        if (!TokenKeys.ContainsKey(TokenKeyVersion))
        {
            yield return new ValidationResult(
                $"ShareLinks:TokenKeys:{TokenKeyVersion} is missing: set the key named by ShareLinks:TokenKeyVersion.",
                [nameof(TokenKeys)]);
        }

        foreach ((byte version, string key) in TokenKeys)
        {
            if (!IsAes256Key(key))
            {
                yield return new ValidationResult(
                    $"ShareLinks:TokenKeys:{version} must be Base64 of a 32 byte AES-256 key.", [nameof(TokenKeys)]);
            }
        }

        if (TokenRotationInterval < TimeSpan.FromMinutes(1) || TokenRotationInterval > TimeSpan.FromDays(1))
        {
            yield return new ValidationResult(
                "TokenRotationInterval must be between 1 minute and 1 day.", [nameof(TokenRotationInterval)]);
        }

        if (SignedInLaunchLifetime < TimeSpan.FromMinutes(5) || SignedInLaunchLifetime > TimeSpan.FromDays(2))
        {
            yield return new ValidationResult(
                "SignedInLaunchLifetime must be between 5 minutes and 2 days.", [nameof(SignedInLaunchLifetime)]);
        }

        if (PublicLaunchLifetime < TimeSpan.FromMinutes(5) || PublicLaunchLifetime > TimeSpan.FromDays(2))
        {
            yield return new ValidationResult(
                "PublicLaunchLifetime must be between 5 minutes and 2 days.", [nameof(PublicLaunchLifetime)]);
        }
    }

    private static bool IsAes256Key(string value)
    {
        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value.Trim(), buffer, out int length) && length == 32;
    }
}
