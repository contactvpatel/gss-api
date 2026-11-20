using System.ComponentModel.DataAnnotations;

namespace GSS.Util.Models;

/// <summary>
/// Individual database connection settings.
/// </summary>
public class ConnectionModel
{
    /// <summary>Host.</summary>
    [Required]
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// Port (1-65535), or blank (the default): SqlClient then uses 1433 for a default instance, or asks SQL Browser for a
    /// named instance given as <c>Host</c> = <c>server\INSTANCE</c>. A port set here bypasses SQL Browser.
    /// </summary>
    [RegularExpression("^([1-9][0-9]{0,3}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])$", ErrorMessage = "Port must be 1-65535.")]
    public string Port { get; set; } = string.Empty;

    /// <summary>Database name.</summary>
    [Required]
    public string DatabaseName { get; set; } = string.Empty;

    /// <summary>User ID.</summary>
    [Required]
    public string UserId { get; set; } = string.Empty;

    /// <summary>Password.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// TLS, with the libpq names (any case). Blank, VerifyFull and VerifyCA: encrypt and validate the server
    /// certificate. Require: encrypt, trust any certificate (self-signed development servers). Prefer, Allow, Disable:
    /// encrypt only the login and what the server forces. Any other value fails startup, so a typo never weakens TLS.
    /// </summary>
    [RegularExpression(@"^\s*$|^(?i:Disable|Allow|Prefer|Require|VerifyCA|VerifyFull)$",
        ErrorMessage = "SslMode must be Disable, Allow, Prefer, Require, VerifyCA or VerifyFull.")]
    public string? SslMode { get; set; }

    /// <summary>
    /// The host name the server certificate is issued to, when <c>Host</c> is an IP address, alias or load balancer
    /// name the certificate does not carry. Keeps certificate validation (blank, VerifyFull, VerifyCA) instead of
    /// falling back to Require, which trusts any certificate. Blank: validate against <c>Host</c>.
    /// </summary>
    public string? HostNameInCertificate { get; set; }

    /// <summary>Max pool size per pod (at least 1, and not below MinPoolSize). Default 20; pods times this must fit the server's 'user connections' limit.</summary>
    [Range(1, int.MaxValue, ErrorMessage = "MaxPoolSize must be at least 1.")]
    public int? MaxPoolSize { get; set; }

    /// <summary>Min pool size (0 or more, not above MaxPoolSize). Default 5.</summary>
    [Range(0, int.MaxValue, ErrorMessage = "MinPoolSize must not be negative.")]
    public int? MinPoolSize { get; set; }

    /// <summary>Command timeout in seconds; 0 = no limit. Default 30.</summary>
    [Range(0, int.MaxValue, ErrorMessage = "CommandTimeout must not be negative.")]
    public int? CommandTimeout { get; set; }

    /// <summary>
    /// Connect timeout in seconds (0-1024; 0 = no limit). Default 5. Also bounds the wait for a free pooled
    /// connection, so an exhausted pool fails fast. Raise it (e.g. 30) for Azure SQL serverless databases that resume
    /// on connect.
    /// </summary>
    [Range(0, 1024, ErrorMessage = "Timeout must be 0-1024 seconds.")]
    public int? Timeout { get; set; }

    /// <summary>
    /// Seconds after which a returned pooled connection is closed instead of reused (SqlClient "Connection Lifetime");
    /// 0 = unlimited. Default 0. Set it (e.g. 300) behind a load balancer or Availability Group so the pool rebalances
    /// after a failover or scale-out.
    /// </summary>
    [Range(0, int.MaxValue, ErrorMessage = "ConnectionLifetime must not be negative.")]
    public int? ConnectionLifetime { get; set; }

    /// <summary>
    /// ReadWrite (blank) or ReadOnly (any case). Set ReadOnly on the Read connection behind an Availability Group
    /// listener with read-only routing, so reads go to a secondary; otherwise the listener sends them to the primary.
    /// </summary>
    [RegularExpression(@"^\s*$|^(?i:ReadWrite|ReadOnly)$", ErrorMessage = "ApplicationIntent must be ReadWrite or ReadOnly.")]
    public string? ApplicationIntent { get; set; }

    /// <summary>
    /// True behind an Availability Group listener or failover cluster instance, so SqlClient tries every listener IP in
    /// parallel and reconnects within seconds after a failover. Default false.
    /// </summary>
    public bool MultiSubnetFailover { get; set; }
}
