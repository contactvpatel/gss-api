using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.DbUp.Core;

/// <summary>
/// The distributed migration lock: a session-owned SQL Server application lock (<c>sp_getapplock</c>), so during a
/// rolling deploy one instance migrates while the others wait, then find nothing pending. Taken on a dedicated,
/// unpooled connection: closing it ends the session, which releases the lock even if the release call never runs.
/// </summary>
public static class MigrationLock
{
    /// <summary><c>sp_getapplock</c> results: granted at once, granted after waiting, timed out.</summary>
    private const int Granted = 0;
    private const int GrantedAfterWait = 1;
    private const int TimedOut = -1;

    private const string AcquireSql = """
        DECLARE @result int;
        EXEC @result = sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = @TimeoutMs;
        SELECT @result;
        """;

    private const string ReleaseSql = """
        IF APPLOCK_MODE('public', @Resource, 'Session') <> 'NoLock'
            EXEC sp_releaseapplock @Resource = @Resource, @LockOwner = 'Session';
        """;

    /// <summary>The connection string for the lock's session: pooling off, so disposing the connection ends the session.</summary>
    public static string ConnectionString(string connectionString)
    {
        return new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
    }

    /// <summary>
    /// Takes the lock, waiting up to <paramref name="timeout"/> for another instance to finish.
    /// </summary>
    /// <exception cref="TimeoutException">Another instance held the lock for the whole timeout.</exception>
    /// <exception cref="InvalidOperationException">SQL Server refused the request (deadlock victim, bad call).</exception>
    public static void Acquire(SqlConnection connection, string resource, TimeSpan timeout, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        ArgumentNullException.ThrowIfNull(logger);

        // A first try without waiting, so a wait is logged before it starts rather than only after it ends.
        int result = Request(connection, resource, TimeSpan.Zero);
        if (result == TimedOut)
        {
            logger.LogInformation(
                "Another instance holds the migration lock {LockResource}; waiting up to {TimeoutSeconds} s for it to finish.",
                resource, timeout.TotalSeconds);
            result = Request(connection, resource, timeout);
        }

        switch (result)
        {
            case Granted or GrantedAfterWait:
                logger.LogInformation("Acquired the migration lock {LockResource}.", resource);
                return;
            case TimedOut:
                throw new TimeoutException(
                    $"Timed out after {timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s waiting for the migration lock " +
                    $"'{resource}' held by another instance. Raise DatabaseMigration:AdvisoryLockTimeoutSeconds if migrations " +
                    "run that long, or find the holder in sys.dm_tran_locks (resource_type APPLICATION).");
            default:
                throw new InvalidOperationException(
                    $"sp_getapplock refused the migration lock '{resource}' with result {result.ToString(CultureInfo.InvariantCulture)}.");
        }
    }

    /// <summary>Releases the lock if this session holds it. Never throws: closing the connection releases it anyway.</summary>
    public static void Release(SqlConnection connection, string resource, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(logger);
        if (connection.State != ConnectionState.Open)
        {
            return;
        }

        try
        {
            using SqlCommand command = new(ReleaseSql, connection);
            command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resource });
            command.ExecuteNonQuery();
        }
        catch (SqlException ex)
        {
            logger.LogWarning(ex, "Releasing the migration lock {LockResource} failed; closing the session releases it.", resource);
        }
    }

    private static int Request(SqlConnection connection, string resource, TimeSpan wait)
    {
        int waitMs = (int)Math.Min(wait.TotalMilliseconds, int.MaxValue);
        using SqlCommand command = new(AcquireSql, connection)
        {
            // The command must outlive the lock wait, or SqlClient cancels it first and the wait looks like a failure.
            CommandTimeout = (int)Math.Min(wait.TotalSeconds + 30, int.MaxValue)
        };
        command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resource });
        command.Parameters.Add(new SqlParameter("@TimeoutMs", SqlDbType.Int) { Value = waitMs });
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
