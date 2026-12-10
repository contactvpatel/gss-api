using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyResultsRepository"/> over Dapper: set-based aggregates of the legacy <c>dbo.SurveyResponse</c> and
/// <c>dbo.SurveyResponseAnswer</c> rows, in one batch with one result set per aggregate. Read only.
/// </summary>
public sealed class SurveyResultsRepository : ISurveyResultsRepository
{
    // A value is an answer when it holds more than spaces. A long value (a signature) counts on its byte length alone,
    // so LEN never reads a large value through; CASE evaluates in order.
    private const string HasValue = "CASE WHEN DATALENGTH(a.[Value]) > 400 THEN 1 WHEN LEN(a.[Value]) > 0 THEN 1 ELSE 0 END = 1";

    // A ranking list: digits and commas only, no empty item. Anything else is left out (never an error).
    private const string RankingList = "a.[Value] NOT LIKE N'%[^0-9,]%' AND a.[Value] NOT LIKE N'%,,%' AND a.[Value] NOT LIKE N',%' AND a.[Value] NOT LIKE N'%,' AND LEN(a.[Value]) > 0";

    // decimal(28, 6): a value of up to 22 integer digits; SUM's decimal(38, 6) then cannot overflow.
    private const string Number = "TRY_CONVERT(decimal(28, 6), LTRIM(RTRIM(a.[Value])))";

    // One pass over dbo.SurveyResponseAnswer: #r is the survey's active responses (IX_SurveyResponse_SurveyId_IsDeleted),
    // #a their active answers, narrow (a value only for the questions whose value is aggregated: a list or ranking cut to
    // 4,000 characters, with [Whole] saying whether it was cut; any other to 201, one more than a shown latest value,
    // which is more than a counted or summed value may hold). Every aggregate then reads #a.
    private const string Sql = $@"DROP TABLE IF EXISTS #r;
DROP TABLE IF EXISTS #a;

SELECT [SurveyResponseId], [LastUpdated]
INTO #r
FROM [dbo].[SurveyResponse]
WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0;

SELECT a.[SurveyResponseAnswerId], a.[SurveyResponseId], a.[QuestionId], a.[ResponseId], r.[LastUpdated],
    CAST(CASE WHEN a.[ResponseId] IS NOT NULL OR {HasValue} THEN 1 ELSE 0 END AS bit) AS [Answered],
    CASE WHEN a.[QuestionId] IN @ListQuestionIds OR a.[QuestionId] IN @RankingQuestionIds THEN CAST(LEFT(a.[Value], 4000) AS nvarchar(4000))
        WHEN a.[QuestionId] IN @ValueQuestionIds THEN CAST(LEFT(a.[Value], 201) AS nvarchar(4000)) END AS [Value],
    CAST(CASE WHEN DATALENGTH(a.[Value]) <= 8000 THEN 1 ELSE 0 END AS bit) AS [Whole]
INTO #a
FROM #r AS r
JOIN [dbo].[SurveyResponseAnswer] AS a ON a.[SurveyResponseId] = r.[SurveyResponseId] AND a.[IsDeleted] = 0;

SELECT COUNT(*) AS [ResponseCount], MAX([LastUpdated]) AS [LastResponseAt] FROM #r;

SELECT a.[QuestionId], COUNT(DISTINCT a.[SurveyResponseId]) AS [Count]
FROM #a AS a
WHERE a.[Answered] = 1
GROUP BY a.[QuestionId];

SELECT c.[QuestionId], c.[ResponseId], c.[Count], o.[Name] AS [ResponseName], e.[EntityName]
FROM (
    SELECT a.[QuestionId], a.[ResponseId], COUNT(DISTINCT a.[SurveyResponseId]) AS [Count]
    FROM #a AS a
    WHERE a.[ResponseId] IS NOT NULL
    GROUP BY a.[QuestionId], a.[ResponseId]) AS c
LEFT JOIN [dbo].[Response] AS o ON o.[ResponseId] = c.[ResponseId]
LEFT JOIN [dbo].[MisEntity] AS e ON e.[EntityId] = c.[ResponseId];

SELECT v.[QuestionId], v.[Value], COUNT(DISTINCT v.[SurveyResponseId]) AS [Count]
FROM (
    SELECT a.[QuestionId], a.[SurveyResponseId], CAST(LOWER(LTRIM(RTRIM(a.[Value]))) AS nvarchar(64)) AS [Value]
    FROM #a AS a
    WHERE a.[QuestionId] IN @ValueCountQuestionIds AND LEN(a.[Value]) <= 64) AS v
WHERE v.[Value] <> N''
GROUP BY v.[QuestionId], v.[Value];

SELECT c.[QuestionId], c.[ResponseId], c.[Count], o.[Name] AS [ResponseName]
FROM (
    SELECT a.[QuestionId], TRY_CAST(LTRIM(RTRIM(s.[value])) AS int) AS [ResponseId], COUNT(DISTINCT a.[SurveyResponseId]) AS [Count]
    FROM #a AS a
    CROSS APPLY STRING_SPLIT(CASE WHEN a.[Whole] = 1 AND a.[Value] NOT LIKE N'%[^0-9, ]%' THEN a.[Value] ELSE N'' END, ',') AS s
    WHERE a.[QuestionId] IN @ListQuestionIds AND LEN(s.[value]) > 0 AND TRY_CAST(LTRIM(RTRIM(s.[value])) AS int) IS NOT NULL
    GROUP BY a.[QuestionId], TRY_CAST(LTRIM(RTRIM(s.[value])) AS int)) AS c
LEFT JOIN [dbo].[Response] AS o ON o.[ResponseId] = c.[ResponseId];

SELECT c.[QuestionId], c.[ResponseId], c.[AveragePosition], c.[Count], o.[Name] AS [ResponseName]
FROM (
    SELECT a.[QuestionId], TRY_CAST(j.[value] AS int) AS [ResponseId],
        CAST(AVG(CAST(j.[key] AS decimal(9, 4)) + 1) AS decimal(9, 4)) AS [AveragePosition],
        COUNT(*) AS [Count]
    FROM #a AS a
    CROSS APPLY OPENJSON(CASE WHEN a.[Whole] = 1 AND {RankingList} THEN CAST(N'[""' AS nvarchar(max)) + REPLACE(CAST(a.[Value] AS nvarchar(max)), N',', N'"",""') + N'""]' ELSE N'[]' END) AS j
    WHERE a.[QuestionId] IN @RankingQuestionIds AND TRY_CAST(j.[value] AS int) IS NOT NULL
    GROUP BY a.[QuestionId], TRY_CAST(j.[value] AS int)) AS c
LEFT JOIN [dbo].[Response] AS o ON o.[ResponseId] = c.[ResponseId];

SELECT n.[QuestionId], COUNT(*) AS [Count], AVG(n.[Number]) AS [Average], MIN(n.[Number]) AS [Min], MAX(n.[Number]) AS [Max]
FROM (
    SELECT a.[QuestionId], {Number} AS [Number]
    FROM #a AS a
    WHERE a.[QuestionId] IN @NumberQuestionIds AND LEN(a.[Value]) <= 100) AS n
WHERE n.[Number] IS NOT NULL
GROUP BY n.[QuestionId];

SELECT l.[QuestionId], l.[Value]
FROM (
    SELECT a.[QuestionId], LEFT(a.[Value], 201) AS [Value],
        ROW_NUMBER() OVER (PARTITION BY a.[QuestionId] ORDER BY a.[LastUpdated] DESC, a.[SurveyResponseAnswerId] DESC) AS [Row]
    FROM #a AS a
    WHERE a.[QuestionId] IN @LatestQuestionIds AND a.[Answered] = 1 AND LEN(a.[Value]) > 0) AS l
WHERE l.[Row] <= 5
ORDER BY l.[QuestionId], l.[Row];

DROP TABLE #a;
DROP TABLE #r;";

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyResultsRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public Task<SurveyResultsAggregate> GetAsync(SurveyResultsQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parameters = new
        {
            query.SurveyId,
            ValueQuestionIds = query.ValueCountQuestionIds.Concat(query.ListQuestionIds).Concat(query.RankingQuestionIds)
                .Concat(query.NumberQuestionIds).Concat(query.LatestQuestionIds).Distinct().ToList(),
            query.ValueCountQuestionIds,
            query.ListQuestionIds,
            query.RankingQuestionIds,
            query.NumberQuestionIds,
            query.LatestQuestionIds
        };

        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager, async (connection, transaction) =>
        {
            using var reader = await connection.QueryMultipleAsync(
                new CommandDefinition(Sql, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            var totals = await reader.ReadSingleAsync<SurveyResultsAggregate>().ConfigureAwait(false);
            totals.Answered = (await reader.ReadAsync<QuestionCountRow>().ConfigureAwait(false)).AsList();
            totals.Responses = (await reader.ReadAsync<OptionCountRow>().ConfigureAwait(false)).AsList();
            totals.Values = (await reader.ReadAsync<ValueCountRow>().ConfigureAwait(false)).AsList();
            totals.ListItems = (await reader.ReadAsync<OptionCountRow>().ConfigureAwait(false)).AsList();
            totals.Positions = (await reader.ReadAsync<PositionRow>().ConfigureAwait(false)).AsList();
            totals.Numbers = (await reader.ReadAsync<NumberStatsRow>().ConfigureAwait(false)).AsList();
            totals.Latest = (await reader.ReadAsync<LatestValueRow>().ConfigureAwait(false)).AsList();
            return totals;
        }, cancellationToken);
    }
}
