using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyCompletionOutboxRepository"/> over Dapper.
/// </summary>
public sealed class SurveyCompletionOutboxRepository : ISurveyCompletionOutboxRepository
{
    private const string Columns = @"[SurveyCompletionOutboxId], [SurveyResponseId], [ApplicationId], [PayloadJson], [Attempts],
       [NextAttemptAt], [DeliveredAt], [FailedAt], [LastError], [Created]";

    private const string InsertSql = @"INSERT INTO [dbo].[SurveyCompletionOutbox]
    ([SurveyResponseId], [ApplicationId], [PayloadJson], [Attempts], [NextAttemptAt], [Created])
OUTPUT INSERTED.[SurveyCompletionOutboxId]
VALUES (@SurveyResponseId, @ApplicationId, @PayloadJson, @Attempts, @NextAttemptAt, @Created);";

    private const string GetSql = "SELECT " + Columns + @"
FROM [dbo].[SurveyCompletionOutbox]
WHERE [SurveyCompletionOutboxId] = @Id";

    private const string DueSql = "SELECT TOP (@Limit) " + Columns + @"
FROM [dbo].[SurveyCompletionOutbox]
WHERE [DeliveredAt] IS NULL AND [FailedAt] IS NULL AND [NextAttemptAt] <= @Now
ORDER BY [NextAttemptAt]";

    private const string ClaimSql = @"UPDATE [dbo].[SurveyCompletionOutbox]
SET [NextAttemptAt] = @LeaseUntil
WHERE [SurveyCompletionOutboxId] = @Id AND [DeliveredAt] IS NULL AND [FailedAt] IS NULL AND [NextAttemptAt] <= @Now";

    private const string RecordSql = @"UPDATE [dbo].[SurveyCompletionOutbox]
SET [Attempts] = @Attempts, [DeliveredAt] = @DeliveredAt, [NextAttemptAt] = @NextAttemptAt, [FailedAt] = @FailedAt,
    [LastError] = @LastError
WHERE [SurveyCompletionOutboxId] = @Id";

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyCompletionOutboxRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public async Task<SurveyCompletionMessage> AddAsync(SurveyCompletionMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        message.SurveyCompletionOutboxId = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QuerySingleAsync<int>(
                new CommandDefinition(InsertSql, message, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return message;
    }

    /// <inheritdoc />
    public Task<SurveyCompletionMessage?> GetAsync(int surveyCompletionOutboxId, CancellationToken cancellationToken = default)
    {
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<SurveyCompletionMessage>(
                new CommandDefinition(GetSql, new { Id = surveyCompletionOutboxId }, transaction, cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyCompletionMessage>> GetDueAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default)
    {
        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyCompletionMessage>(
                new CommandDefinition(DueSql, new { Now = nowUtc, Limit = limit }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> TryClaimAsync(
        int surveyCompletionOutboxId, DateTime nowUtc, DateTime leaseUntilUtc, CancellationToken cancellationToken = default)
    {
        int rows = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                ClaimSql,
                new { Id = surveyCompletionOutboxId, Now = nowUtc, LeaseUntil = leaseUntilUtc },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public Task RecordAttemptAsync(
        int surveyCompletionOutboxId,
        int attempts,
        DateTime? deliveredAtUtc,
        DateTime nextAttemptAtUtc,
        DateTime? failedAtUtc,
        string? lastError,
        CancellationToken cancellationToken = default)
    {
        string? error = lastError is { Length: > 1000 } ? lastError[..1000] : lastError;
        return DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                RecordSql,
                new
                {
                    Id = surveyCompletionOutboxId,
                    Attempts = attempts,
                    DeliveredAt = deliveredAtUtc,
                    NextAttemptAt = nextAttemptAtUtc,
                    FailedAt = failedAtUtc,
                    LastError = error
                },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }
}
