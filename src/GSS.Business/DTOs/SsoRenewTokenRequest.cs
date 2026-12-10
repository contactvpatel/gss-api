using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GSS.Business.DTOs;

/// <summary>
/// Request DTO for renewing an SSO authentication token. It has no length rule: SSO decides what its tokens are.
/// </summary>
public sealed record SsoRenewTokenRequest
{
    /// <summary>
    /// Refresh token used to obtain a new access token. Leave it out when the browser holds it in the refresh cookie.
    /// </summary>
    public string? RefreshToken { get; init; }

    /// <summary>Prints no members: the only one is a secret.</summary>
    [SuppressMessage("CodeQuality", "IDE0051", Justification = "Called by the compiler-generated ToString.")]
    [SuppressMessage("CodeQuality", "IDE0060", Justification = "Signature fixed by the record ToString contract.")]
    private bool PrintMembers(StringBuilder builder)
    {
        return false;
    }
}

