using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyEntity</c>.
/// </summary>
public sealed class SurveyEntityRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyEntity>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyEntityRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyEntityId], [SurveyId], [GeoLevelId], [EntityTypeId], [EntityId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyEntity]";

    protected override string TableName => "SurveyEntity";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("GeoLevelId", e => e.GeoLevelId),
        Column("EntityTypeId", e => e.EntityTypeId),
        Column("EntityId", e => e.EntityId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyEntity]
                ([SurveyId], [GeoLevelId], [EntityTypeId], [EntityId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @GeoLevelId, @EntityTypeId, @EntityId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyEntity]
            SET [SurveyId] = @SurveyId, [GeoLevelId] = @GeoLevelId, [EntityTypeId] = @EntityTypeId, [EntityId] = @EntityId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyEntityId] = @SurveyEntityId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyEntity>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyEntity>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [SurveyEntityId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> BelongsToSurveyAsync(int surveyEntityId, int surveyId, CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveyEntity] WHERE [SurveyEntityId] = @SurveyEntityId AND [SurveyId] = @SurveyId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveyEntityId = surveyEntityId, SurveyId = surveyId }, cancellationToken).ConfigureAwait(false);
    }
}
