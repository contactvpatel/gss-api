using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json.Serialization;

namespace GSS.Business.DTOs;

/// <summary>
/// Response DTO containing SSO authentication information after token renewal.
/// </summary>
public sealed record SsoAuthResponse
{
    /// <summary>
    /// New access token.
    /// </summary>
    [JsonPropertyName("token")]
    public required string AccessToken { get; init; }

    /// <summary>
    /// New refresh token. Not in the response body: it is set as an HttpOnly cookie.
    /// </summary>
    public string? RefreshToken { get; init; }

    /// <summary>
    /// OpenID Connect ID token.
    /// </summary>
    public string? IdToken { get; init; }

    /// <summary>Lifetime of the access token in seconds.</summary>
    public long ExpiresIn { get; init; }

    /// <summary>Granted OAuth scopes.</summary>
    public string? Scope { get; init; }

    /// <summary>OAuth token type.</summary>
    public string? TokenType { get; init; }

    /// <summary>Prints only non-secret members, so a logged or asserted response never shows its tokens.</summary>
    [SuppressMessage("CodeQuality", "IDE0051", Justification = "Called by the compiler-generated ToString.")]
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ExpiresIn = ").Append(ExpiresIn);
        return true;
    }
}

