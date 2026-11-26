using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyFieldRule</c>.
/// </summary>
public sealed class SurveyFieldRuleRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyFieldRule>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyFieldRuleRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyFieldRuleId], [SurveyId], [Name], [LogicalOperatorId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyFieldRule]";

    protected override string TableName => "SurveyFieldRule";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("Name", e => e.Name, "VARCHAR(50)"),
        Column("LogicalOperatorId", e => e.LogicalOperatorId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyFieldRule]
                ([SurveyId], [Name], [LogicalOperatorId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @Name, @LogicalOperatorId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyFieldRule]
            SET [SurveyId] = @SurveyId, [Name] = @Name, [LogicalOperatorId] = @LogicalOperatorId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyFieldRuleId] = @SurveyFieldRuleId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyFieldRule>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyFieldRule>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [Name], [SurveyFieldRuleId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> BelongsToSurveyAsync(int surveyFieldRuleId, int surveyId, CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveyFieldRule] WHERE [SurveyFieldRuleId] = @SurveyFieldRuleId AND [SurveyId] = @SurveyId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveyFieldRuleId = surveyFieldRuleId, SurveyId = surveyId }, cancellationToken).ConfigureAwait(false);
    }
}
