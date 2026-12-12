using ApiPipeline.NET;
using ApiPipeline.NET.RateLimiting;

namespace GSS.Api.RateLimiting;

/// <summary>
/// Partitions an anonymous share-link launch request (<c>share-link-open</c> and <c>share-link-save</c> routes that carry
/// a launch key) by that key instead of the client IP. A QR code or a link on a screen sends a whole crowd through one
/// NAT address; the launch key is minted per respondent after the CAPTCHA. A signed-in caller keeps the built-in
/// per-user bucket, and a request without a valid key falls back to the IP, so inventing keys gains nothing (the
/// pipeline caps identity partitions and the <c>global</c> policy still limits the address).
/// </summary>
public sealed class LaunchKeyPartitionKeyResolver : IRateLimitPartitionKeyResolver
{
    private const string PartitionType = "launch";
    private const string RouteKey = "launchKey";

    /// <inheritdoc />
    public RateLimitPartitionKey? Resolve(HttpContext httpContext, ApiPipelineRateLimitPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(policy);

        if ((policy.Name != "share-link-save" && policy.Name != "share-link-open")
            || httpContext.User.Identity?.IsAuthenticated == true)
        {
            return null;
        }

        return httpContext.Request.RouteValues.TryGetValue(RouteKey, out object? value)
            && Guid.TryParse(value?.ToString(), out Guid launchKey)
            ? new RateLimitPartitionKey(PartitionType, launchKey.ToString("N"))
            : null;
    }
}
