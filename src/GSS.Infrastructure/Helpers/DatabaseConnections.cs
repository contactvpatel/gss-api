using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using GSS.Core.Exceptions;
using Microsoft.Data.SqlClient;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Opens request-path connections. Every repository, Unit of Work and cleanup open goes through
/// <see cref="OpenAsync(DbConnection, CancellationToken)"/>, so a pool wait that runs out becomes a classified <see cref="DatabaseException"/> (503)
/// instead of a 500, and an unreachable server trips a per-server <see cref="DatabaseOpenCircuit"/> so later opens
/// fail at once. Health checks do not use it: they must report the server's real state.
/// </summary>
public static class DatabaseConnections
{
    /// <summary>The message of the translated pool-wait timeout; never returned to clients.</summary>
    public const string PoolWaitTimeoutMessage =
        "No pooled database connection became free within the connect timeout: the pool is exhausted, or its connections " +
        "are waiting on a slow or unreachable server.";

    private static readonly ConcurrentDictionary<string, DatabaseOpenCircuit> Circuits = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Opens the connection if it is closed. While the server's circuit is open it fails at once with
    /// <see cref="DatabaseFailure.Unavailable"/>. SqlClient reports "the timeout period elapsed prior to obtaining a
    /// connection from the pool" as a plain <see cref="InvalidOperationException"/>; on a new connection built from the
    /// validated settings that is the only one Open throws (the others mean an open, disposed or unconfigured
    /// connection, which the factory never returns), so it is rethrown as <see cref="DatabaseFailure.Timeout"/>.
    /// Server and network failures stay <c>SqlException</c>s, classified by their number, and count toward the circuit.
    /// </summary>
    /// <exception cref="DatabaseException">The circuit is open, or no pooled connection became free in time.</exception>
    public static Task OpenAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return OpenAsync(connection, CircuitFor(connection), cancellationToken);
    }

    /// <summary><see cref="OpenAsync(DbConnection, CancellationToken)"/> with an explicit circuit (tests).</summary>
    public static async Task OpenAsync(DbConnection connection, DatabaseOpenCircuit circuit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(circuit);
        if (connection.State != ConnectionState.Closed)
        {
            return;
        }

        if (circuit.IsOpen)
        {
            DatabaseMetrics.RecordCircuitRejection();
            throw new DatabaseException(
                DatabaseFailure.Unavailable,
                $"Database server '{connection.DataSource}' refused or timed out {circuit.FailureThreshold} consecutive connection " +
                $"attempts; failing fast for {circuit.BreakDuration.TotalSeconds:0} s before trying again.");
        }

        long started = Stopwatch.GetTimestamp();
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            DatabaseMetrics.RecordWait(Stopwatch.GetElapsedTime(started));
            circuit.RecordSuccess();
        }
        catch (SqlException ex) when (SqlServerErrors.Classify(ex) is DatabaseFailure.Unavailable or DatabaseFailure.Timeout)
        {
            if (circuit.RecordFailure())
            {
                DatabaseMetrics.RecordCircuitOpened();
            }

            throw;
        }
        catch (InvalidOperationException ex) when (ex is not ObjectDisposedException && connection.State == ConnectionState.Closed)
        {
            DatabaseMetrics.RecordWait(Stopwatch.GetElapsedTime(started));
            DatabaseMetrics.RecordTimeout();
            throw new DatabaseException(DatabaseFailure.Timeout, PoolWaitTimeoutMessage, ex);
        }
    }

    private static DatabaseOpenCircuit CircuitFor(DbConnection connection)
    {
        // One circuit per server: an outage affects every pool on it (read and write settings to one server share it).
        return Circuits.GetOrAdd(connection.DataSource, static _ => new DatabaseOpenCircuit(TimeProvider.System));
    }
}
