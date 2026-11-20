using System.Data.Common;
using GSS.Core.Exceptions;
using Microsoft.Data.SqlClient;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// SQL Server error numbers (<see cref="SqlException.Number"/>, <see cref="SqlError.Number"/>) the data layer acts
/// on. SqlClient never sets ADO.NET's <see cref="DbException.SqlState"/>, so the number is the only reliable signal.
/// </summary>
public static class SqlServerErrors
{
    /// <summary>Command or connection timeout (raised by SqlClient, not the server).</summary>
    public const int Timeout = -2;

    /// <summary>Violation of a PRIMARY KEY or UNIQUE constraint.</summary>
    public const int UniqueConstraintViolation = 2627;

    /// <summary>Duplicate key row in a unique index.</summary>
    public const int UniqueIndexViolation = 2601;

    /// <summary>The transaction was chosen as the deadlock victim and rolled back.</summary>
    public const int Deadlock = 1205;

    /// <summary>Snapshot isolation update conflict: another transaction changed the row; rolled back.</summary>
    public const int SnapshotUpdateConflict = 3960;

    /// <summary>Lock request time out period exceeded (<c>SET LOCK_TIMEOUT</c>); aborts the statement only, not the transaction.</summary>
    public const int LockTimeout = 1222;

    /// <summary>Cannot open the database requested by the login (missing database or no access).</summary>
    public const int CannotOpenDatabase = 4060;

    /// <summary>Errors of this severity or above close the connection.</summary>
    private const byte FatalSeverity = 20;

    /// <summary>
    /// Connection-level failures: the database was not reached, refused the login, or is failing over. Network errors
    /// (SNI/Win32: 2, 53, 64, 121, 233, 10053, 10054, 10060, 10061, 11001), login (18456, 4060), Availability Group or
    /// database transitions (976, 978, 983, 4221) and Azure SQL failovers and reconfigurations (40143, 40197, 40613,
    /// 42108, 42109, 49918, 49919, 49920).
    /// </summary>
    private static readonly HashSet<int> UnavailableNumbers =
    [
        -1, 2, 53, 64, 121, 233, 10053, 10054, 10060, 10061, 11001,
        CannotOpenDatabase, 18456,
        976, 978, 983, 4221,
        40143, 40197, 40613, 42108, 42109, 49918, 49919, 49920
    ];

    /// <summary>
    /// The server is short of a resource or throttles: insufficient memory (701), memory grant timeouts (8645, 8651),
    /// out of lock resources (1204), Azure SQL busy or over its request/session limits (40501, 10928, 10929).
    /// </summary>
    private static readonly HashSet<int> OverloadedNumbers = [701, 8645, 8651, 1204, 40501, 10928, 10929];

    /// <summary>The failure kind of one SQL Server error, or null when it is none of the kinds (a bug: a 500).</summary>
    public static DatabaseFailure? Classify(int number, byte severity)
    {
        return number switch
        {
            Timeout => DatabaseFailure.Timeout,
            UniqueConstraintViolation or UniqueIndexViolation => DatabaseFailure.UniqueViolation,
            Deadlock or SnapshotUpdateConflict or LockTimeout => DatabaseFailure.ConcurrencyConflict,
            _ when OverloadedNumbers.Contains(number) => DatabaseFailure.Overloaded,
            _ when UnavailableNumbers.Contains(number) || severity >= FatalSeverity => DatabaseFailure.Unavailable,
            _ => null
        };
    }

    /// <summary>The failure kind of the exception's errors: the first error that has one.</summary>
    public static DatabaseFailure? Classify(SqlException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        foreach (SqlError error in exception.Errors)
        {
            if (Classify(error.Number, error.Class) is { } failure)
            {
                return failure;
            }
        }

        return exception.Errors.Count == 0 ? Classify(exception.Number, exception.Class) : null;
    }

    /// <summary>
    /// True for a failure after which the whole transaction was rolled back by the server and running it again is
    /// safe: deadlock victim or snapshot update conflict.
    /// </summary>
    public static bool IsRetryableTransactionFailure(DbException exception)
    {
        return exception is SqlException sql && HasError(sql, n => n is Deadlock or SnapshotUpdateConflict);
    }

    /// <summary>True when the login could not open the configured database (it is missing or the login has no access).</summary>
    public static bool IsDatabaseMissing(DbException exception)
    {
        return exception is SqlException sql && HasError(sql, n => n == CannotOpenDatabase);
    }

    /// <summary>The first error number, for logs.</summary>
    public static int ErrorNumber(DbException exception)
    {
        return exception is SqlException sql ? sql.Number : exception.ErrorCode;
    }

    private static bool HasError(SqlException exception, Func<int, bool> match)
    {
        if (exception.Errors.Count == 0)
        {
            return match(exception.Number);
        }

        foreach (SqlError error in exception.Errors)
        {
            if (match(error.Number))
            {
                return true;
            }
        }

        return false;
    }
}
