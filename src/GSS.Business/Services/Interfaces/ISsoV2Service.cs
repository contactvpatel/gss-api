using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// SSO operations: wraps the Core SSO client and owns every token-keyed cache entry (validation, ASM security).
/// </summary>
public interface ISsoV2Service
{
    /// <summary>Exchanges an authorization code and PKCE verifier. An invalid grant returns null.</summary>
    Task<SsoAuthResponse?> ExchangeCodeAsync(string code, string verifier, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the token with SSO. A valid result is cached until <paramref name="tokenExpiresAtUtc"/> (the token's
    /// <c>exp</c>, already parsed by the caller; null = not cached); a rejection is cached for 5 seconds.
    /// False when WSO2 refuses the token. Transport and internal failures propagate.
    /// </summary>
    /// <exception cref="Core.Exceptions.ExternalServiceException">SSO could not answer; the caller answers 503, not 401.</exception>
    Task<bool> ValidateTokenAsync(string token, DateTimeOffset? tokenExpiresAtUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renews tokens; null when SSO refuses the renewal. On success or cancellation during the call, the old access
    /// token's cached validation and ASM security are removed, so its next use is re-checked with SSO.
    /// </summary>
    /// <exception cref="Core.Exceptions.ExternalServiceException">SSO could not answer (outage, timeout, open circuit).</exception>
    Task<SsoAuthResponse?> RenewTokenAsync(string accessToken, string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the access token (WSO2 revokes its refresh token with it). After a revocation attempt, removes the token's
    /// cached validation, ASM access, and <paramref name="userId"/>'s cached MIS positions, even if WSO2's response did
    /// not reach the API.
    /// </summary>
    /// <param name="token">Bearer token to end.</param>
    /// <param name="userId">Person ID of the authenticated caller, or null. Pass only an ID taken from a validated token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="Core.Exceptions.ExternalServiceException">SSO could not answer (outage, timeout, open circuit).</exception>
    Task LogoutAsync(string token, string? userId, CancellationToken cancellationToken = default);
}
