using System.Data;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="IIdempotencyRepository"/> over Dapper. Lock, read and save run on the Unit of Work's connection, so the
/// stored response commits with the create it belongs to.
/// </summary>
public sealed class IdempotencyRepository : IIdempotencyRepository
{
    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Uses the Unit of Work's connection for lock, read and save; a connection of its own for cleanup.</summary>
    public IdempotencyRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    // Application lock on the key, owned by the transaction (held until it commits or rolls back). sp_getapplock
    // returns its result instead of throwing: 0/1 granted, -1 timed out, -2 canceled, -3 deadlock victim, -999 bad call.
    private const string LockSql = @"DECLARE @result int;
EXEC @result = sp_getapplock @Resource = @LockKey, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @TimeoutMs;
SELECT @result;";

    private const string FindSql = @"SELECT [userid] AS UserId, [idempotencykey] AS [Key], [requesthash] AS RequestHash,
       [statuscode] AS StatusCode, [responsebody] AS ResponseBody, [location] AS Location
FROM [dbo].[IdempotencyKey]
WHERE [userid] = @UserId AND [idempotencykey] = @IdemKey AND [createdat] >= @SavedAfter";

    private const string SaveSql = @"MERGE INTO [dbo].[IdempotencyKey] AS target
USING (SELECT @UserId, @IdemKey) AS source ([userid], [idempotencykey])
ON target.[userid] = source.[userid] AND target.[idempotencykey] = source.[idempotencykey]
WHEN MATCHED THEN UPDATE SET [requesthash] = @RequestHash, [statuscode] = @StatusCode,
    [responsebody] = @ResponseBody, [location] = @Location, [createdat] = @CreatedAt
WHEN NOT MATCHED THEN INSERT ([userid], [idempotencykey], [requesthash], [statuscode], [responsebody], [location], [createdat])
    VALUES (@UserId, @IdemKey, @RequestHash, @StatusCode, @ResponseBody, @Location, @CreatedAt);";

    private const string DeleteExpiredSql = @"DELETE TOP (@BatchSize) FROM [dbo].[IdempotencyKey]
WHERE [createdat] < @CreatedBefore";

    /// <inheritdoc />
    public async Task<bool> TryLockKeyAsync(int userId, string key, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        // The resource is nvarchar(255): a 255-character key plus the prefix is longer, so long keys lock by their hash.
        string resource = $"idempotency:{userId}:{key}";
        if (resource.Length > 255)
        {
            resource = $"idempotency:{userId}:sha256:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}";
        }

        int result = await InTransactionAsync((connection, transaction) => connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                LockSql,
                new { LockKey = new DbString { Value = resource, Length = 255 }, TimeoutMs = (int)wait.TotalMilliseconds },
                transaction,
                cancellationToken: cancellationToken))).ConfigureAwait(false);

        return result switch
        {
            >= 0 => true,
            -1 or -3 => false,
            _ => throw new InvalidOperationException($"sp_getapplock refused the idempotency lock with result {result}.")
        };
    }

    /// <inheritdoc />
    public Task<IdempotencyRecord?> FindAsync(int userId, string key, DateTime savedAfterUtc, CancellationToken cancellationToken = default)
    {
        return InTransactionAsync((connection, transaction) => connection.QueryFirstOrDefaultAsync<IdempotencyRecord>(
            new CommandDefinition(FindSql, new { UserId = userId, IdemKey = key, SavedAfter = savedAfterUtc }, transaction, cancellationToken: cancellationToken)));
    }

    /// <inheritdoc />
    public Task SaveAsync(IdempotencyRecord record, DateTime createdAtUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        return InTransactionAsync((connection, transaction) => connection.ExecuteAsync(
            new CommandDefinition(SaveSql, new
            {
                record.UserId,
                IdemKey = record.Key,
                record.RequestHash,
                record.StatusCode,
                record.ResponseBody,
                record.Location,
                CreatedAt = createdAtUtc
            }, transaction, cancellationToken: cancellationToken)));
    }

    /// <inheritdoc />
    public async Task<int> DeleteExpiredAsync(DateTime createdBeforeUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        // A background job: its own connection, never the request's transaction.
        var connection = _connectionFactory.CreateWriteConnection();
        await using (connection.ConfigureAwait(false))
        {
            await DatabaseConnections.OpenAsync(connection, cancellationToken).ConfigureAwait(false);
            return await connection.ExecuteAsync(new CommandDefinition(
                DeleteExpiredSql, new { CreatedBefore = createdBeforeUtc, BatchSize = batchSize }, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }
    }

    /// <summary>Runs one call on the Unit of Work transaction's connection; there is no useful call outside it.</summary>
    private async Task<TResult> InTransactionAsync<TResult>(Func<IDbConnection, IDbTransaction, Task<TResult>> call)
    {
        var transaction = _transactionManager.GetCurrentTransaction();
        if (transaction?.Connection is not IDbConnection connection)
        {
            throw new InvalidOperationException(
                "Idempotency keys are locked, read and saved inside the request's Unit of Work transaction; none is open.");
        }

        using (_transactionManager.EnterCommand())
        {
            return await call(connection, transaction).ConfigureAwait(false);
        }
    }
}
