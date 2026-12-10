using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyResponseExportRepository"/> over Dapper. Responses are read through
/// <c>IX_SurveyResponse_SurveyId_IsDeleted</c>, answers by response ID a batch at a time
/// (<c>IX_SurveyResponseAnswer_SurveyResponseId</c>), so an export never holds every answer at once.
/// </summary>
public sealed class SurveyResponseExportRepository : ISurveyResponseExportRepository
{
    private const string CountSql = "SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0";

    private const string ResponsesSql = @"SELECT r.[SurveyResponseId], r.[CreatedBy], r.[PersonId], e.[EntityName], r.[Created], r.[LastUpdated]
FROM [dbo].[SurveyResponse] AS r
LEFT JOIN [dbo].[MisEntity] AS e ON e.[EntityId] = COALESCE(r.[EntityId], r.[PersonEntityId])
WHERE r.[SurveyId] = @SurveyId AND r.[IsDeleted] = 0
ORDER BY r.[SurveyResponseId]";

    private const string AnswersSql = @"SELECT [SurveyResponseAnswerId], [SurveyResponseId], [QuestionId], [ResponseId], [Value]
FROM [dbo].[SurveyResponseAnswer]
WHERE [SurveyResponseId] IN @Ids AND [IsDeleted] = 0
ORDER BY [SurveyResponseId], [SurveyResponseAnswerId]";

    private const string OptionNamesSql = "SELECT [ResponseId], [Name] FROM [dbo].[Response] WHERE [ResponseId] IN @Ids";

    private const string Columns = @"[SurveyResponseExportId], [SurveyId], [Format], [Status], [RequestedBy], [RequestedAt], [Attempts],
       [NextAttemptAt], [CompletedAt], [ResponseCount], [FileName], [LastError], [ExpiresAt]";

    private const string InsertSql = @"INSERT INTO [dbo].[SurveyResponseExport]
    ([SurveyId], [Format], [Status], [RequestedBy], [RequestedAt], [Attempts], [NextAttemptAt], [ExpiresAt])
OUTPUT INSERTED.[SurveyResponseExportId]
VALUES (@SurveyId, @Format, @Status, @RequestedBy, @RequestedAt, 0, @NextAttemptAt, @ExpiresAt);";

    private const string PendingSql = "SELECT TOP (1) " + Columns + @"
FROM [dbo].[SurveyResponseExport]
WHERE [SurveyId] = @SurveyId AND [RequestedBy] = @RequestedBy AND [Format] = @Format AND [Status] IN (N'Queued', N'Running')
ORDER BY [SurveyResponseExportId] DESC";

    private const string ListSql = "SELECT " + Columns + @"
FROM [dbo].[SurveyResponseExport]
WHERE [SurveyId] = @SurveyId AND [RequestedBy] = @RequestedBy AND [ExpiresAt] > @Now
ORDER BY [SurveyResponseExportId] DESC";

    private const string FileSql = @"SELECT [FileName], [Format], [Content]
FROM [dbo].[SurveyResponseExport]
WHERE [SurveyResponseExportId] = @Id AND [SurveyId] = @SurveyId AND [RequestedBy] = @RequestedBy
  AND [Status] = N'Ready' AND [ExpiresAt] > @Now AND [Content] IS NOT NULL";

    private const string DueSql = "SELECT TOP (@Limit) " + Columns + @"
FROM [dbo].[SurveyResponseExport]
WHERE [Status] IN (N'Queued', N'Running') AND [NextAttemptAt] <= @Now
ORDER BY [NextAttemptAt]";

    private const string ClaimSql = @"UPDATE [dbo].[SurveyResponseExport]
SET [Status] = N'Running', [Attempts] = [Attempts] + 1, [NextAttemptAt] = @LeaseUntil
WHERE [SurveyResponseExportId] = @Id AND [Status] IN (N'Queued', N'Running') AND [NextAttemptAt] <= @Now";

    private const string CompleteSql = @"UPDATE [dbo].[SurveyResponseExport]
SET [Status] = N'Ready', [FileName] = @FileName, [Content] = @Content, [ResponseCount] = @ResponseCount,
    [CompletedAt] = @CompletedAt, [LastError] = NULL
WHERE [SurveyResponseExportId] = @Id";

    private const string FailureSql = @"UPDATE [dbo].[SurveyResponseExport]
SET [Status] = CASE WHEN @FailedAt IS NULL THEN N'Queued' ELSE N'Failed' END, [NextAttemptAt] = @NextAttemptAt,
    [CompletedAt] = @FailedAt, [LastError] = @LastError
WHERE [SurveyResponseExportId] = @Id AND [Status] = N'Running' AND [Attempts] = @Attempt";

    private const string DeleteExpiredSql = @"DELETE TOP (@Limit) FROM [dbo].[SurveyResponseExport] WHERE [ExpiresAt] <= @Now";

    private const int MaxErrorLength = 400;

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyResponseExportRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public Task<int> CountResponsesAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteScalarAsync<int>(
                new CommandDefinition(CountSql, new { SurveyId = surveyId }, transaction, cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyResponseRow>> GetResponsesAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyResponseRow>(
                new CommandDefinition(ResponsesSql, new { SurveyId = surveyId }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyResponseAnswerRecord>> GetAnswersAsync(IReadOnlyList<int> surveyResponseIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyResponseIds);
        if (surveyResponseIds.Count == 0)
        {
            return [];
        }

        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyResponseAnswerRecord>(
                new CommandDefinition(AnswersSql, new { Ids = surveyResponseIds.Distinct().ToList() }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, string>> GetOptionNamesAsync(IReadOnlyList<int> responseIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responseIds);
        if (responseIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        var rows = await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryAsync<(int ResponseId, string Name)>(new CommandDefinition(
                OptionNamesSql, new { Ids = responseIds.Distinct().ToList() }, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => r.ResponseId, r => r.Name);
    }

    /// <inheritdoc />
    public async Task<SurveyResponseExportRecord> AddAsync(SurveyResponseExportRecord export, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(export);
        export.SurveyResponseExportId = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QuerySingleAsync<int>(
                new CommandDefinition(InsertSql, export, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        export.Attempts = 0;
        return export;
    }

    /// <inheritdoc />
    public Task<SurveyResponseExportRecord?> FindPendingAsync(int surveyId, int requestedBy, string format, CancellationToken cancellationToken = default)
    {
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<SurveyResponseExportRecord>(new CommandDefinition(
                PendingSql, new { SurveyId = surveyId, RequestedBy = requestedBy, Format = format }, transaction, cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyResponseExportRecord>> ListAsync(int surveyId, int requestedBy, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyResponseExportRecord>(new CommandDefinition(
                ListSql, new { SurveyId = surveyId, RequestedBy = requestedBy, Now = nowUtc }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SurveyResponseExportFile?> GetFileAsync(
        int surveyResponseExportId, int surveyId, int requestedBy, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var row = await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<(string FileName, string Format, byte[] Content)?>(new CommandDefinition(
                FileSql,
                new { Id = surveyResponseExportId, SurveyId = surveyId, RequestedBy = requestedBy, Now = nowUtc },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return row is { } file ? new SurveyResponseExportFile(file.FileName, file.Format, file.Content) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyResponseExportRecord>> GetDueAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default)
    {
        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyResponseExportRecord>(new CommandDefinition(
                DueSql, new { Now = nowUtc, Limit = limit }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> TryClaimAsync(int surveyResponseExportId, DateTime nowUtc, DateTime leaseUntilUtc, CancellationToken cancellationToken = default)
    {
        int rows = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                ClaimSql, new { Id = surveyResponseExportId, Now = nowUtc, LeaseUntil = leaseUntilUtc }, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public Task CompleteAsync(
        int surveyResponseExportId, SurveyResponseExportFile file, int responseCount, DateTime completedAtUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        return DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                CompleteSql,
                new
                {
                    Id = surveyResponseExportId,
                    file.FileName,
                    file.Content,
                    ResponseCount = responseCount,
                    CompletedAt = completedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> RecordFailureAsync(
        int surveyResponseExportId, int attempt, string error, DateTime nextAttemptAtUtc, DateTime? failedAtUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);
        string lastError = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        int written = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                FailureSql,
                new { Id = surveyResponseExportId, Attempt = attempt, LastError = lastError, NextAttemptAt = nextAttemptAtUtc, FailedAt = failedAtUtc },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return written > 0;
    }

    /// <inheritdoc />
    public Task<int> DeleteExpiredAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default)
    {
        return DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                DeleteExpiredSql, new { Now = nowUtc, Limit = limit }, transaction, cancellationToken: cancellationToken)),
            cancellationToken);
    }
}
