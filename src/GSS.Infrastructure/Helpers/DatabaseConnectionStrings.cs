using GSS.Util.Models;
using Microsoft.Data.SqlClient;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Builds provider connection strings from <see cref="ConnectionModel"/> settings. Lives in Infrastructure so only
/// this layer references the database provider.
/// </summary>
public static class DatabaseConnectionStrings
{
    /// <summary>
    /// Pool size used when <see cref="ConnectionModel.MaxPoolSize"/> is unset. Per pod and connection string: busy
    /// connections are about requests per second times query seconds (1000/s at 5 ms is 5), and every pod's pool counts
    /// against the server's 'user connections' limit.
    /// </summary>
    public const int DefaultMaxPoolSize = 20;

    /// <summary>Pool size used when <see cref="ConnectionModel.MinPoolSize"/> is unset.</summary>
    public const int DefaultMinPoolSize = 5;

    /// <summary>
    /// Connect timeout used when <see cref="ConnectionModel.Timeout"/> is unset. In SqlClient it also bounds how long a
    /// request waits for a free pooled connection, so it is short: an exhausted pool fails fast (503) instead of
    /// queueing requests for 15 s.
    /// </summary>
    public const int DefaultConnectTimeout = 5;

    /// <summary>Command timeout used when <see cref="ConnectionModel.CommandTimeout"/> is unset.</summary>
    public const int DefaultCommandTimeout = 30;

    /// <summary>Builds the connection string (SQL Server).</summary>
    public static string Create(ConnectionModel databaseConnectionModel, string applicationName)
    {
        ArgumentNullException.ThrowIfNull(databaseConnectionModel);

        return CreateSQLServerConnectionString(databaseConnectionModel, applicationName);
    }

    /// <summary>
    /// SQL Server connection string; unset options get the defaults above. <see cref="ConnectionModel.SslMode"/> uses
    /// the libpq names: blank, VerifyFull and VerifyCA encrypt and validate the server certificate (SqlClient's own
    /// default); Require encrypts without validating it; Prefer, Allow and Disable encrypt only what the server forces
    /// (SqlClient always encrypts the login).
    /// </summary>
    private static string CreateSQLServerConnectionString(ConnectionModel databaseConnectionModel, string applicationName)
    {
        (var encrypt, bool trustServerCertificate) = databaseConnectionModel.SslMode?.Trim().ToUpperInvariant() switch
        {
            "REQUIRE" => (SqlConnectionEncryptOption.Mandatory, true),
            "PREFER" or "ALLOW" or "DISABLE" => (SqlConnectionEncryptOption.Optional, true),
            _ => (SqlConnectionEncryptOption.Mandatory, false)
        };

        var builder = new SqlConnectionStringBuilder
        {
            // Host alone when Port is blank: a named instance (server\INSTANCE) then resolves its port through SQL Browser.
            DataSource = $"{databaseConnectionModel.Host}{(string.IsNullOrWhiteSpace(databaseConnectionModel.Port) ? "" : $",{databaseConnectionModel.Port.Trim()}")}",
            InitialCatalog = databaseConnectionModel.DatabaseName,
            UserID = databaseConnectionModel.UserId,
            Password = databaseConnectionModel.Password,

            Encrypt = encrypt,
            TrustServerCertificate = trustServerCertificate,

            MaxPoolSize = databaseConnectionModel.MaxPoolSize ?? DefaultMaxPoolSize,
            MinPoolSize = databaseConnectionModel.MinPoolSize ?? DefaultMinPoolSize,

            // "Connection Lifetime": a pooled connection older than this is closed when returned, so after a failover or
            // a scale-out the pool rebalances. 0 keeps connections until they break.
            LoadBalanceTimeout = databaseConnectionModel.ConnectionLifetime ?? 0,

            // After a failed open, the default (Auto, on-premises) makes every open fail at once for 5 s, doubling to
            // 60 s: one blip becomes thousands of errors. NeverBlock retries each open; resilience stays with callers.
            PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock,

            CommandTimeout = databaseConnectionModel.CommandTimeout ?? DefaultCommandTimeout,
            ConnectTimeout = databaseConnectionModel.Timeout ?? DefaultConnectTimeout,

            ApplicationName = applicationName,
            ApplicationIntent = string.Equals(databaseConnectionModel.ApplicationIntent?.Trim(), "ReadOnly", StringComparison.OrdinalIgnoreCase)
                ? ApplicationIntent.ReadOnly
                : ApplicationIntent.ReadWrite,
            MultiSubnetFailover = databaseConnectionModel.MultiSubnetFailover,

            // Off: a command never shares its connection (IDapperTransactionManager.EnterCommand) and Dapper buffers
            // results, so MARS has no use here; it would add session multiplexing to every packet (a few percent in a
            // local measurement) and SqlClient's MARS code paths for nothing.
            MultipleActiveResultSets = false,
            PersistSecurityInfo = false
        };

        if (!string.IsNullOrWhiteSpace(databaseConnectionModel.HostNameInCertificate))
        {
            builder.HostNameInCertificate = databaseConnectionModel.HostNameInCertificate.Trim();
        }

        return builder.ConnectionString;
    }
}
