namespace GSS.Util.Models;

/// <summary>
/// Cloudflare's published Turnstile test keys. Their secrets accept (or refuse) every token and their site keys draw a
/// widget that always passes, so a deployment using one has no CAPTCHA at all.
/// </summary>
public static class CaptchaTestKeys
{
    // "1x" always passes, "2x" always fails, "3x" forces an interactive challenge; each secret is the prefix plus "AA".
    private static readonly string[] SecretPrefixes = [.. new[] { "1x", "2x", "3x" }.Select(p => p + new string('0', 31))];

    private static readonly string[] SiteKeys =
    [
        "1x00000000000000000000AA", "2x00000000000000000000AB", "3x00000000000000000000FF"
    ];

    /// <summary>Whether <paramref name="secret"/> is one of Cloudflare's test secrets.</summary>
    public static bool IsTestSecret(string? secret)
    {
        string value = secret?.Trim() ?? string.Empty;
        return SecretPrefixes.Any(p => value.StartsWith(p, StringComparison.Ordinal));
    }

    /// <summary>Whether <paramref name="siteKey"/> is one of Cloudflare's test site keys.</summary>
    public static bool IsTestSiteKey(string? siteKey)
    {
        string value = siteKey?.Trim() ?? string.Empty;
        return SiteKeys.Contains(value, StringComparer.Ordinal);
    }
}
