using GSS.Core.Models;

namespace GSS.Core.Interfaces.Services;

/// <summary>
/// SSO HTTP client: token validation, renewal and logout.
/// </summary>
public interface ISsoV2Service
{
    /// <summary>Exchanges an authorization code and PKCE verifier. An invalid grant returns null.</summary>
    Task<SsoAuthResponse?> ExchangeCodeAsync(string code, string verifier, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the token with WSO2 introspection. Inactive tokens and tokens for another client are rejected.
    /// </summary>
    /// <exception cref="Exceptions.ExternalServiceException">SSO could not answer (outage, timeout, open circuit).</exception>
    Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renews tokens: null when the refresh grant is invalid.
    /// </summary>
    /// <exception cref="Exceptions.ExternalServiceException">
    /// SSO could not answer (outage, timeout, open circuit), or answered 2xx without both tokens.
    /// </exception>
    Task<SsoAuthResponse?> RenewTokenAsync(string refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the access token.
    /// </summary>
    /// <exception cref="Exceptions.ExternalServiceException">SSO could not answer (outage, timeout, open circuit), or refused.</exception>
    Task LogoutAsync(string token, CancellationToken cancellationToken = default);
}
