using System.Data.Common;
using System.Globalization;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// READ_COMMITTED_SNAPSHOT (RCSI): with it on, the default Read Committed isolation reads row versions, so readers
/// never block writers and writers never block readers. Without it, every read takes shared locks and, under load,
/// queues behind writes (and deadlocks with them). The API requires it but never turns it on: that needs
/// ALTER DATABASE and exclusive access, which a DBA grants once.
/// </summary>
public static class ReadCommittedSnapshot
{
    /// <summary>Reads the setting of the connection's database (any user can read its own database's row).</summary>
    public const string CheckSql = "SELECT CAST(is_read_committed_snapshot_on AS int) FROM sys.databases WHERE database_id = DB_ID()";

    /// <summary>True when the open connection's database has READ_COMMITTED_SNAPSHOT on.</summary>
    public static async Task<bool> IsOnAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var command = connection.CreateCommand();
        await using (command.ConfigureAwait(false))
        {
            command.CommandText = CheckSql;
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return Convert.ToInt32(value, CultureInfo.InvariantCulture) == 1;
        }
    }

    /// <summary>
    /// The statement a DBA runs once. WITH ROLLBACK IMMEDIATE rolls back other sessions' open transactions so the
    /// change can take exclusive access; run it in a quiet window.
    /// </summary>
    public static string EnableStatement(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return $"ALTER DATABASE [{databaseName.Replace("]", "]]", StringComparison.Ordinal)}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;";
    }
}
