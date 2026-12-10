using System.Text.Json.Serialization;

namespace GSS.Core.Models;

/// <summary>
/// Response model containing SSO authentication information after token renewal.
/// </summary>
public class SsoAuthResponse
{
    /// <summary>
    /// New access token.
    /// </summary>
    [JsonPropertyName("access_token")]
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>
    /// New refresh token.
    /// </summary>
    [JsonPropertyName("refresh_token")]
    public string RefreshToken { get; set; } = string.Empty;

    /// <summary>
    /// OpenID Connect ID token.
    /// </summary>
    [JsonPropertyName("id_token")]
    public string? IdToken { get; set; }

    /// <summary>Access token lifetime in seconds.</summary>
    [JsonPropertyName("expires_in")]
    public long ExpiresIn { get; set; }

    /// <summary>OAuth scopes.</summary>
    public string? Scope { get; set; }

    /// <summary>OAuth token type.</summary>
    [JsonPropertyName("token_type")]
    public string? TokenType { get; set; }
}
