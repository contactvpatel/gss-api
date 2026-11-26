using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyFieldRuleCondition</c>.
/// </summary>
public sealed class SurveyFieldRuleConditionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyFieldRuleCondition>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyFieldRuleConditionRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyFieldRuleConditionId], [SurveyFieldRuleId], [QuestionId], [ComparisonOperatorId], [ResponseId], [ResponseValue],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyFieldRuleCondition]";

    protected override string TableName => "SurveyFieldRuleCondition";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyFieldRuleId", e => e.SurveyFieldRuleId),
        Column("QuestionId", e => e.QuestionId),
        Column("ComparisonOperatorId", e => e.ComparisonOperatorId),
        Column("ResponseId", e => e.ResponseId),
        Column("ResponseValue", e => e.ResponseValue, "VARCHAR(500)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyFieldRuleCondition]
                ([SurveyFieldRuleId], [QuestionId], [ComparisonOperatorId], [ResponseId], [ResponseValue],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyFieldRuleId, @QuestionId, @ComparisonOperatorId, @ResponseId, @ResponseValue,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyFieldRuleCondition]
            SET [SurveyFieldRuleId] = @SurveyFieldRuleId, [QuestionId] = @QuestionId, [ComparisonOperatorId] = @ComparisonOperatorId, [ResponseId] = @ResponseId, [ResponseValue] = @ResponseValue,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyFieldRuleConditionId] = @SurveyFieldRuleConditionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyFieldRuleCondition>> GetByRulesAsync(
        IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyFieldRuleIds);
        if (surveyFieldRuleIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyFieldRuleCondition>(
            Select + @" WHERE [SurveyFieldRuleId] IN @Ids AND [IsDeleted] = 0
                ORDER BY [SurveyFieldRuleId], [SurveyFieldRuleConditionId]",
            new { Ids = surveyFieldRuleIds },
            cancellationToken).ConfigureAwait(false);
    }
}
