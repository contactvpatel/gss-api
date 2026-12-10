using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyFieldRuleEffect</c>.
/// </summary>
public sealed class SurveyFieldRuleEffectRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyFieldRuleEffect>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyFieldRuleEffectRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyFieldRuleEffectId], [SurveyFieldRuleId], [EffectType], [QuestionId], [ResponseId], [Value],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyFieldRuleEffect]";

    protected override string TableName => "SurveyFieldRuleEffect";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyFieldRuleId", e => e.SurveyFieldRuleId),
        Column("EffectType", e => e.EffectType, "VARCHAR(20)"),
        Column("QuestionId", e => e.QuestionId),
        Column("ResponseId", e => e.ResponseId),
        Column("Value", e => e.Value, "NVARCHAR(500)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyFieldRuleEffect]
                ([SurveyFieldRuleId], [EffectType], [QuestionId], [ResponseId], [Value],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyFieldRuleId, @EffectType, @QuestionId, @ResponseId, @Value,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyFieldRuleEffect]
            SET [SurveyFieldRuleId] = @SurveyFieldRuleId, [EffectType] = @EffectType, [QuestionId] = @QuestionId,
                [ResponseId] = @ResponseId, [Value] = @Value, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyFieldRuleEffectId] = @SurveyFieldRuleEffectId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyFieldRuleEffect>> GetByRulesAsync(
        IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyFieldRuleIds);
        if (surveyFieldRuleIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyFieldRuleEffect>(
            Select + @" WHERE [SurveyFieldRuleId] IN @Ids AND [IsDeleted] = 0
                ORDER BY [SurveyFieldRuleId], [SurveyFieldRuleEffectId]",
            new { Ids = surveyFieldRuleIds },
            cancellationToken).ConfigureAwait(false);
    }
}
