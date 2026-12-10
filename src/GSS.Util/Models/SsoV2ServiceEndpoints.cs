using System.ComponentModel.DataAnnotations;
using GSS.Util.Validation;

namespace GSS.Util.Models;

/// <summary>
/// SSO service endpoint paths.
/// </summary>
public class SsoV2ServiceEndpoints
{
    /// <summary>
    /// Endpoint for token validation.
    /// </summary>
    [Required]
    [RelativePath]
    public string Introspect { get; set; } = string.Empty;

    /// <summary>
    /// Endpoint for token renewal.
    /// </summary>
    [Required]
    [RelativePath]
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// Endpoint for user logout.
    /// </summary>
    [Required]
    [RelativePath]
    public string Revoke { get; set; } = string.Empty;
}
