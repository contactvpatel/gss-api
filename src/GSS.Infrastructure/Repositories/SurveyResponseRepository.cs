using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyResponseRepository"/> over Dapper, on the legacy <c>dbo.SurveyResponse</c> and
/// <c>dbo.SurveyResponseAnswer</c> tables, writing the same columns the old answer form wrote.
/// </summary>
public sealed class SurveyResponseRepository : ISurveyResponseRepository
{
    /// <summary>How long a save waits for another save of the same answers to finish.</summary>
    private const int LockTimeoutMs = 10_000;

    /// <summary>sp_getapplock's resource is nvarchar(255).</summary>
    private const int MaxResourceLength = 255;

    // sp_getapplock returns its result instead of throwing: 0/1 granted, -1 timed out, -2 canceled, -3 deadlock victim.
    private const string LockSql = @"DECLARE @result int;
EXEC @result = sp_getapplock @Resource = @Resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @TimeoutMs;
SELECT @result;";

    // The old answer form's lookup (SurveyResponseRepository.Get): with an event, that event and, when named, that
    // person; with an occurrence, that occurrence. Optional filters, so the plan is compiled per call.
    private const string FindSql = @"SELECT TOP (1) [SurveyResponseId], [SurveyId], [EventId], [GeoLevelId], [EntityId],
       [DepartmentId], [RoleId], [PositionId], [SurveyOccurrenceId], [ApplicationId], [PersonId], [PersonEntityId],
       [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
FROM [dbo].[SurveyResponse]
WHERE [SurveyId] = @SurveyId AND [ApplicationId] = @ApplicationId AND [IsDeleted] = 0
  AND (@EventId IS NULL OR ([EventId] = @EventId AND (@PersonId IS NULL OR [PersonId] = @PersonId)))
  AND (@SurveyOccurrenceId IS NULL OR [SurveyOccurrenceId] = @SurveyOccurrenceId)
ORDER BY [SurveyResponseId]
OPTION (RECOMPILE)";

    private const string FindLinkSql = @"SELECT TOP (1) [SurveyResponseId], [SurveyId], [EventId], [GeoLevelId], [EntityId],
       [DepartmentId], [RoleId], [PositionId], [SurveyOccurrenceId], [ApplicationId], [PersonId], [PersonEntityId],
       [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
FROM [dbo].[SurveyResponse]
WHERE [SurveyId] = @SurveyId AND [ApplicationId] IN @ApplicationIds AND [CreatedBy] = @PersonId AND [IsDeleted] = 0
ORDER BY [SurveyResponseId]";

    private const string CountByApplicationSql = @"SELECT [ApplicationId], COUNT(*) AS [Total]
FROM [dbo].[SurveyResponse]
WHERE [SurveyId] = @SurveyId AND [ApplicationId] IN @ApplicationIds AND [IsDeleted] = 0
GROUP BY [ApplicationId]";

    private const string AnswersSql = @"SELECT [SurveyResponseAnswerId], [SurveyResponseId], [QuestionId], [ResponseId], [Value]
FROM [dbo].[SurveyResponseAnswer]
WHERE [SurveyResponseId] = @SurveyResponseId AND [IsDeleted] = 0
ORDER BY [SurveyResponseAnswerId]";

    private const string InsertSql = @"INSERT INTO [dbo].[SurveyResponse]
    ([SurveyId], [EventId], [GeoLevelId], [EntityId], [DepartmentId], [RoleId], [PositionId], [SurveyOccurrenceId],
     [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy], [ApplicationId], [PersonId], [PersonEntityId])
OUTPUT INSERTED.[SurveyResponseId]
VALUES
    (@SurveyId, @EventId, @GeoLevelId, @EntityId, @DepartmentId, @RoleId, @PositionId, @SurveyOccurrenceId,
     0, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy, @ApplicationId, @PersonId, @PersonEntityId);";

    private const string UpdateSql = @"UPDATE [dbo].[SurveyResponse]
SET [PersonId] = @PersonId, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
WHERE [SurveyResponseId] = @SurveyResponseId AND [IsDeleted] = 0";

    private const string InsertAnswersSql = @"INSERT INTO [dbo].[SurveyResponseAnswer]
    ([SurveyResponseId], [QuestionId], [ResponseId], [Value], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
SELECT j.[SurveyResponseId], j.[QuestionId], j.[ResponseId], j.[Value], 0, @Now, @UserId, @Now, @UserId
FROM OPENJSON(@Json) WITH ([SurveyResponseId] int, [QuestionId] int, [ResponseId] int, [Value] nvarchar(max)) AS j;";

    private const string UpdateAnswersSql = @"UPDATE a
SET a.[ResponseId] = j.[ResponseId], a.[Value] = j.[Value], a.[LastUpdated] = @Now, a.[LastUpdatedBy] = @UserId
FROM [dbo].[SurveyResponseAnswer] AS a
JOIN OPENJSON(@Json) WITH ([SurveyResponseAnswerId] int, [ResponseId] int, [Value] nvarchar(max)) AS j
    ON a.[SurveyResponseAnswerId] = j.[SurveyResponseAnswerId];";

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyResponseRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public Task LockAsync(SurveyResponseLookup lookup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        string resource = lookup.LockName();
        if (resource.Length > MaxResourceLength)
        {
            resource = "survey-response:sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resource)));
        }

        return LockResourceAsync(resource, cancellationToken);
    }

    /// <inheritdoc />
    public async Task LockResourceAsync(string resource, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(resource.Length, MaxResourceLength, nameof(resource));

        int result = await DapperCalls.InTransactionAsync(_transactionManager,
            (connection, transaction) => connection.ExecuteScalarAsync<int>(new CommandDefinition(
                LockSql,
                new { Resource = new DbString { Value = resource, Length = 255 }, TimeoutMs = LockTimeoutMs },
                transaction,
                cancellationToken: cancellationToken)),
            "The survey response lock").ConfigureAwait(false);

        EnsureLockGranted(result);
    }

    /// <summary>
    /// Reads sp_getapplock's result. A wait that ran out (-1) is a busy database, not a bug: it surfaces as a database
    /// timeout (503), like the other waits that run out. Any other refusal is unexpected.
    /// </summary>
    public static void EnsureLockGranted(int result)
    {
        switch (result)
        {
            case >= 0:
                return;
            case -1:
                throw new DatabaseException(
                    DatabaseFailure.Timeout, "Timed out waiting for the survey response lock; another save of the same answers is still running.");
            default:
                throw new InvalidOperationException($"sp_getapplock refused the survey response lock with result {result}.");
        }
    }

    /// <inheritdoc />
    public Task<SurveyResponseRecord?> FindAsync(SurveyResponseLookup lookup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<SurveyResponseRecord>(new CommandDefinition(
                FindSql,
                new { lookup.SurveyId, lookup.ApplicationId, lookup.EventId, lookup.SurveyOccurrenceId, lookup.PersonId },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<SurveyResponseRecord?> FindLinkResponseAsync(
        int surveyId, IReadOnlyList<Guid> applicationIds, int personId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(applicationIds);
        if (applicationIds.Count == 0)
        {
            return Task.FromResult<SurveyResponseRecord?>(null);
        }

        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<SurveyResponseRecord>(new CommandDefinition(
                FindLinkSql,
                new { SurveyId = surveyId, ApplicationIds = applicationIds, PersonId = personId },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Dictionary<Guid, int>> CountByApplicationIdsAsync(
        int surveyId, IReadOnlyList<Guid> applicationIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(applicationIds);
        if (applicationIds.Count == 0)
        {
            return [];
        }

        var rows = await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<(Guid ApplicationId, int Total)>(new CommandDefinition(
                CountByApplicationSql,
                new { SurveyId = surveyId, ApplicationIds = applicationIds },
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => r.ApplicationId, r => r.Total);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyResponseAnswerRecord>> GetAnswersAsync(int surveyResponseId, CancellationToken cancellationToken = default)
    {
        return await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            async (connection, transaction) => (await connection.QueryAsync<SurveyResponseAnswerRecord>(new CommandDefinition(
                AnswersSql, new { SurveyResponseId = surveyResponseId }, transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false)).AsList(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SurveyResponseRecord> AddAsync(SurveyResponseRecord response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.SurveyResponseId = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QuerySingleAsync<int>(
                new CommandDefinition(InsertSql, response, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return response;
    }

    /// <inheritdoc />
    public Task UpdateAsync(SurveyResponseRecord response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        return DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                UpdateSql,
                new { response.SurveyResponseId, response.PersonId, response.LastUpdated, response.LastUpdatedBy },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveAnswersAsync(
        IReadOnlyList<SurveyResponseAnswerRecord> answers, int userId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var updated = answers.Where(a => a.SurveyResponseAnswerId > 0)
            .Select(a => new UpdatedAnswer(a.SurveyResponseAnswerId, a.ResponseId, a.Value)).ToList();
        var added = answers.Where(a => a.SurveyResponseAnswerId <= 0)
            .Select(a => new AddedAnswer(a.SurveyResponseId, a.QuestionId, a.ResponseId, a.Value)).ToList();

        if (updated.Count > 0)
        {
            await ExecuteJsonAsync(UpdateAnswersSql, JsonSerializer.Serialize(updated), userId, nowUtc, cancellationToken).ConfigureAwait(false);
        }

        if (added.Count > 0)
        {
            await ExecuteJsonAsync(InsertAnswersSql, JsonSerializer.Serialize(added), userId, nowUtc, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<int> ExecuteJsonAsync(string sql, string json, int userId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        return DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { Json = new DbString { Value = json, IsAnsi = false, Length = -1 }, UserId = userId, Now = nowUtc },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken);
    }

    // Property names are the OPENJSON column paths.
    private sealed record UpdatedAnswer(int SurveyResponseAnswerId, int? ResponseId, string? Value);

    private sealed record AddedAnswer(int SurveyResponseId, int QuestionId, int? ResponseId, string? Value);
}
