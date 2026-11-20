using System.Data.Common;
using GSS.Util.Models;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// The connections every pod of this service can hold on one SQL Server, against the server's <c>user connections</c>
/// limit. SQL Server allows up to 32,767 by default, so the check matters mainly where a DBA lowered that limit; idle
/// pooled connections cost little, while busy ones are bounded by worker threads, which no connection count shows.
/// </summary>
public static class DatabaseConnectionBudget
{
    /// <summary>Pods assumed when <see cref="DbConnectionModel.MaxReplicas"/> is unset.</summary>
    public const int DefaultMaxReplicas = 1;

    /// <summary>The server's limit when <c>user connections</c> is 0 (unlimited up to the engine maximum).</summary>
    public const int EngineMaxConnections = 32767;

    /// <summary>
    /// The configured limit (0 means the engine maximum) and the user sessions open now. Counting every session needs
    /// VIEW SERVER STATE; without it the count is NULL (the login would see only its own session) and the check is skipped.
    /// </summary>
    public const string AvailableConnectionsSql = """
        SELECT
            ISNULL(NULLIF((SELECT CAST(value_in_use AS int) FROM sys.configurations WHERE name = 'user connections'), 0), 32767),
            CASE WHEN HAS_PERMS_BY_NAME(NULL, NULL, 'VIEW SERVER STATE') = 1
                THEN (SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE is_user_process = 1)
            END
        """;

    private const string DefaultPort = "1433";

    /// <summary>
    /// Most pooled connections all pods open to the write server (<paramref name="write"/> true) or the read server:
    /// MaxReplicas times every pool on that server. Identical read and write settings share one pool.
    /// </summary>
    public static int Required(DbConnectionModel settings, bool write)
    {
        ArgumentNullException.ThrowIfNull(settings);
        (var target, var other) = write ? (settings.Write, settings.Read) : (settings.Read, settings.Write);

        int perPod = MaxPool(target);
        if (SameServer(target, other) && !SamePool(target, other))
        {
            perPod += MaxPool(other);
        }

        return (settings.MaxReplicas ?? DefaultMaxReplicas) * perPod;
    }

    /// <summary>True when both settings reach the same server (host and port), so one check covers both.</summary>
    public static bool SameServer(ConnectionModel first, ConnectionModel second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return string.Equals(first.Host.Trim(), second.Host.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(Port(first), Port(second), StringComparison.Ordinal);
    }

    /// <summary>
    /// The further user connections the server accepts (its limit minus the user sessions open now), read on an open
    /// connection; null when the login lacks VIEW SERVER STATE, so the open sessions cannot be counted.
    /// </summary>
    public static async Task<int?> GetAvailableAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.CommandText = AvailableConnectionsSql;
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                int limit = reader.GetInt32(0);
                return await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false) ? null : limit - reader.GetInt32(1);
            }
        }
    }

    private static int MaxPool(ConnectionModel connection)
    {
        return connection.MaxPoolSize ?? DatabaseConnectionStrings.DefaultMaxPoolSize;
    }

    /// <summary>SqlClient shares one pool only between identical connection strings.</summary>
    private static bool SamePool(ConnectionModel first, ConnectionModel second)
    {
        return string.Equals(
            DatabaseConnectionStrings.Create(first, string.Empty),
            DatabaseConnectionStrings.Create(second, string.Empty),
            StringComparison.Ordinal);
    }

    private static string Port(ConnectionModel connection)
    {
        return string.IsNullOrWhiteSpace(connection.Port) ? DefaultPort : connection.Port.Trim();
    }
}
