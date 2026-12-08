using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyResponseBrowseRepository"/> over Dapper. Every read seeks
/// <c>IX_SurveyResponse_SurveyId_IsDeleted</c>, whose rows carry the clustered <c>SurveyResponseId</c>. Counting and
/// skipping run over that index alone, so they grow with the survey's size but stay cheap; a page reads the full rows
/// and entity names only for the IDs it returns (a deferred join: on a 25,000-response survey page 500 took 5 ms
/// instead of 66 ms when every skipped row was read too).
/// </summary>
public sealed class SurveyResponseBrowseRepository : ISurveyResponseBrowseRepository
{
    private const string Columns = @"r.[SurveyResponseId], r.[CreatedBy], r.[PersonId], e.[EntityName], r.[Created], r.[LastUpdated]";

    private const string EntityJoin = "LEFT JOIN [dbo].[MisEntity] AS e ON e.[EntityId] = COALESCE(r.[EntityId], r.[PersonEntityId])";

    private const string PageSql = $@"WITH [PageIds] AS (
    SELECT [SurveyResponseId] FROM [dbo].[SurveyResponse]
    WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0
    ORDER BY [SurveyResponseId]
    OFFSET @Skip ROWS FETCH NEXT @PageSize ROWS ONLY)
SELECT {Columns}
FROM [PageIds] AS p
JOIN [dbo].[SurveyResponse] AS r ON r.[SurveyResponseId] = p.[SurveyResponseId]
{EntityJoin}
ORDER BY r.[SurveyResponseId];

SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0;";

    private const string PlaceSql = $@"SELECT {Columns}
FROM [dbo].[SurveyResponse] AS r
{EntityJoin}
WHERE r.[SurveyResponseId] = @SurveyResponseId AND r.[SurveyId] = @SurveyId AND r.[IsDeleted] = 0;

SELECT
    (SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 AND [SurveyResponseId] <= @SurveyResponseId) AS [Number],
    (SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0) AS [Total],
    (SELECT MAX([SurveyResponseId]) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 AND [SurveyResponseId] < @SurveyResponseId) AS [PreviousId],
    (SELECT MIN([SurveyResponseId]) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 AND [SurveyResponseId] > @SurveyResponseId) AS [NextId];";

    private const string EntityNamesSql = "SELECT [EntityId], [EntityName] FROM [dbo].[MisEntity] WHERE [EntityId] IN @EntityIds";

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyResponseBrowseRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public Task<SurveyResponsePageRows> GetPageAsync(int surveyId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        var parameters = new { SurveyId = surveyId, Skip = (long)(page - 1) * pageSize, PageSize = pageSize };
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager, async (connection, transaction) =>
        {
            using var reader = await connection.QueryMultipleAsync(
                new CommandDefinition(PageSql, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            var rows = (await reader.ReadAsync<SurveyResponseRow>().ConfigureAwait(false)).AsList();
            int total = await reader.ReadSingleAsync<int>().ConfigureAwait(false);
            return new SurveyResponsePageRows { Rows = rows, Total = total };
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<SurveyResponsePlace?> GetPlaceAsync(int surveyId, int surveyResponseId, CancellationToken cancellationToken = default)
    {
        var parameters = new { SurveyId = surveyId, SurveyResponseId = surveyResponseId };
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager, async (connection, transaction) =>
        {
            using var reader = await connection.QueryMultipleAsync(
                new CommandDefinition(PlaceSql, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            var row = await reader.ReadSingleOrDefaultAsync<SurveyResponseRow>().ConfigureAwait(false);
            var place = await reader.ReadSingleAsync<SurveyResponsePlace>().ConfigureAwait(false);
            if (row is null)
            {
                return null;
            }

            place.Row = row;
            return place;
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, string>> GetEntityNamesAsync(IReadOnlyList<int> entityIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        if (entityIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        var rows = await DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryAsync<(int EntityId, string EntityName)>(new CommandDefinition(
                EntityNamesSql, new { EntityIds = entityIds.Distinct().ToList() }, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return rows.Where(r => !string.IsNullOrWhiteSpace(r.EntityName)).ToDictionary(r => r.EntityId, r => r.EntityName);
    }
}
