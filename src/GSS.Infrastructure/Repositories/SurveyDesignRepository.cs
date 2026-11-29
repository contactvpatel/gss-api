using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyDesign</c>.
/// </summary>
public sealed class SurveyDesignRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyDesign>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyDesignRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyDesignId], [SurveyId], [SurveyThemeId], [OverridesJson], [ThankYouJson],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyDesign]";

    protected override string TableName => "SurveyDesign";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("SurveyThemeId", e => e.SurveyThemeId),
        Column("OverridesJson", e => e.OverridesJson),
        Column("ThankYouJson", e => e.ThankYouJson)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyDesign]
                ([SurveyId], [SurveyThemeId], [OverridesJson], [ThankYouJson],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @SurveyThemeId, @OverridesJson, @ThankYouJson,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyDesign]
            SET [SurveyId] = @SurveyId, [SurveyThemeId] = @SurveyThemeId, [OverridesJson] = @OverridesJson,
                [ThankYouJson] = @ThankYouJson,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyDesignId] = @SurveyDesignId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<SurveyDesign?> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryFirstOrDefaultAsync<SurveyDesign>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, int>> CountSurveysByThemeAsync(
        IReadOnlyList<int> surveyThemeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyThemeIds);
        if (surveyThemeIds.Count == 0)
        {
            return new Dictionary<int, int>();
        }

        var rows = await QueryAsync<(int SurveyThemeId, int Surveys)>(
            @"SELECT d.[SurveyThemeId], COUNT(*)
              FROM [dbo].[SurveyDesign] d
              JOIN [dbo].[Survey] s ON s.[SurveyId] = d.[SurveyId] AND s.[IsDeleted] = 0
              WHERE d.[SurveyThemeId] IN @Ids AND d.[IsDeleted] = 0
              GROUP BY d.[SurveyThemeId]",
            new { Ids = surveyThemeIds.ToArray() },
            cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(r => r.SurveyThemeId, r => r.Surveys);
    }
}
