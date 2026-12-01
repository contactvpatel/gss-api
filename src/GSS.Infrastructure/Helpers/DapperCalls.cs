using System.Data;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// One Dapper call for repositories of tables that are not entities (no soft delete or audit columns): on the Unit of
/// Work transaction's connection when one is open (one call at a time), otherwise on a connection of its own, opened by
/// <see cref="DatabaseConnections.OpenAsync(System.Data.Common.DbConnection, CancellationToken)"/> and disposed after.
/// </summary>
public static class DapperCalls
{
    /// <summary>Runs a read.</summary>
    public static Task<TResult> ReadAsync<TResult>(
        IDapperConnectionFactory connectionFactory,
        IDapperTransactionManager transactionManager,
        Func<IDbConnection, IDbTransaction?, Task<TResult>> call,
        CancellationToken cancellationToken)
    {
        return RunAsync(connectionFactory, transactionManager, write: false, call, cancellationToken);
    }

    /// <summary>Runs a write.</summary>
    public static Task<TResult> WriteAsync<TResult>(
        IDapperConnectionFactory connectionFactory,
        IDapperTransactionManager transactionManager,
        Func<IDbConnection, IDbTransaction?, Task<TResult>> call,
        CancellationToken cancellationToken)
    {
        return RunAsync(connectionFactory, transactionManager, write: true, call, cancellationToken);
    }

    /// <summary>Runs a call that is only meaningful inside the open Unit of Work transaction (e.g. a lock).</summary>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    public static async Task<TResult> InTransactionAsync<TResult>(
        IDapperTransactionManager transactionManager,
        Func<IDbConnection, IDbTransaction, Task<TResult>> call,
        string what)
    {
        ArgumentNullException.ThrowIfNull(transactionManager);
        ArgumentNullException.ThrowIfNull(call);
        var transaction = transactionManager.GetCurrentTransaction();
        if (transaction?.Connection is not IDbConnection connection)
        {
            throw new InvalidOperationException($"{what} runs inside the request's Unit of Work transaction; none is open.");
        }

        using (transactionManager.EnterCommand())
        {
            return await call(connection, transaction).ConfigureAwait(false);
        }
    }

    private static async Task<TResult> RunAsync<TResult>(
        IDapperConnectionFactory connectionFactory,
        IDapperTransactionManager transactionManager,
        bool write,
        Func<IDbConnection, IDbTransaction?, Task<TResult>> call,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connectionFactory);
        ArgumentNullException.ThrowIfNull(transactionManager);
        ArgumentNullException.ThrowIfNull(call);

        var transaction = transactionManager.GetCurrentTransaction();
        if (transaction?.Connection is IDbConnection transactionConnection)
        {
            using (transactionManager.EnterCommand())
            {
                return await call(transactionConnection, transaction).ConfigureAwait(false);
            }
        }

        var connection = write ? connectionFactory.CreateWriteConnection() : connectionFactory.CreateReadConnection();
        await using (connection.ConfigureAwait(false))
        {
            await DatabaseConnections.OpenAsync(connection, cancellationToken).ConfigureAwait(false);
            return await call(connection, null).ConfigureAwait(false);
        }
    }
}
