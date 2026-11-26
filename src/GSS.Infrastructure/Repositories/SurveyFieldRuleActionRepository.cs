using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyFieldRuleAction</c>.
/// </summary>
public sealed class SurveyFieldRuleActionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyFieldRuleAction>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyFieldRuleActionRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyFieldRuleActionId], [SurveyFieldRuleId], [ActionId], [QuestionId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyFieldRuleAction]";

    protected override string TableName => "SurveyFieldRuleAction";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyFieldRuleId", e => e.SurveyFieldRuleId),
        Column("ActionId", e => e.ActionId),
        Column("QuestionId", e => e.QuestionId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyFieldRuleAction]
                ([SurveyFieldRuleId], [ActionId], [QuestionId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyFieldRuleId, @ActionId, @QuestionId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyFieldRuleAction]
            SET [SurveyFieldRuleId] = @SurveyFieldRuleId, [ActionId] = @ActionId, [QuestionId] = @QuestionId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyFieldRuleActionId] = @SurveyFieldRuleActionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyFieldRuleAction>> GetByRulesAsync(
        IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyFieldRuleIds);
        if (surveyFieldRuleIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyFieldRuleAction>(
            Select + @" WHERE [SurveyFieldRuleId] IN @Ids AND [IsDeleted] = 0
                ORDER BY [SurveyFieldRuleId], [SurveyFieldRuleActionId]",
            new { Ids = surveyFieldRuleIds },
            cancellationToken).ConfigureAwait(false);
    }
}
