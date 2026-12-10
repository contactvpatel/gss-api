using System.ComponentModel.DataAnnotations;
using GSS.Util.Validation;

namespace GSS.Util.Models;

/// <summary>
/// SSO client settings.
/// </summary>
public class SsoV2ServiceOptions : IValidatableObject
{
    /// <summary>Base URL: HTTPS to an external host, checked at startup.</summary>
    [Required]
    [ExternalHttpsUrl]
    public string Url { get; set; } = string.Empty;

    /// <summary>Exact issuer expected in access and ID tokens.</summary>
    [Required, ExternalHttpsUrl]
    public string Issuer { get; set; } = string.Empty;

    /// <summary>OAuth client registered for GSS.</summary>
    [Required]
    public string ClientId { get; set; } = string.Empty;

    /// <summary>OAuth client credential.</summary>
    [Required]
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Registered UI callback URL. Local development may use a loopback redirect.</summary>
    [Required]
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>Endpoint paths.</summary>
    [Required]
    public SsoV2ServiceEndpoints Endpoint { get; set; } = new();

    /// <summary>
    /// Path of the refresh cookie: the public path of the SSO endpoints as the browser calls them. Behind a gateway that
    /// adds a prefix (e.g. <c>/gss/api/v1/sso</c>) set it to that path, or the browser never sends the cookie.
    /// </summary>
    public string RefreshCookiePath { get; set; } = "/api/v1/sso";

    /// <summary>Validates the nested endpoint paths, which DataAnnotations would skip.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in NestedValidation.Validate(Endpoint, nameof(Endpoint)))
        {
            yield return result;
        }

        if (!IsCookiePath(RefreshCookiePath))
        {
            yield return new ValidationResult(
                "RefreshCookiePath must be an absolute path such as /api/v1/sso, without a query, ';' or whitespace.", [nameof(RefreshCookiePath)]);
        }

        if (!IsCleanAbsoluteUri(RedirectUri, out var redirect) ||
            (redirect!.Scheme != Uri.UriSchemeHttps && !(redirect.Scheme == Uri.UriSchemeHttp && redirect.IsLoopback)))
        {
            yield return new ValidationResult("RedirectUri must use HTTPS, or HTTP on loopback.", [nameof(RedirectUri)]);
        }

        if (!IsCleanAbsoluteUri(Url, out _))
        {
            yield return new ValidationResult("Url must not contain credentials, a query or a fragment.", [nameof(Url)]);
        }

        if (!IsCleanAbsoluteUri(Issuer, out _))
        {
            yield return new ValidationResult("Issuer must not contain credentials, a query or a fragment.", [nameof(Issuer)]);
        }
    }

    private static bool IsCookiePath(string value)
    {
        return value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal) &&
            !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is ';' or '?' or '#' or ',');
    }

    private static bool IsCleanAbsoluteUri(string value, out Uri? uri)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.UserInfo.Length == 0 &&
            uri.Query.Length == 0 && uri.Fragment.Length == 0;
    }
}
