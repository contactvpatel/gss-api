using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyFieldRuleBranch</c>.
/// </summary>
public sealed class SurveyFieldRuleBranchRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyFieldRuleBranch>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyFieldRuleBranchRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyFieldRuleBranchId], [SurveyFieldRuleId], [BranchType], [SectionId], [EndingJson],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyFieldRuleBranch]";

    protected override string TableName => "SurveyFieldRuleBranch";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyFieldRuleId", e => e.SurveyFieldRuleId),
        Column("BranchType", e => e.BranchType, "VARCHAR(20)"),
        Column("SectionId", e => e.SectionId),
        Column("EndingJson", e => e.EndingJson)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyFieldRuleBranch]
                ([SurveyFieldRuleId], [BranchType], [SectionId], [EndingJson],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyFieldRuleId, @BranchType, @SectionId, @EndingJson,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyFieldRuleBranch]
            SET [SurveyFieldRuleId] = @SurveyFieldRuleId, [BranchType] = @BranchType, [SectionId] = @SectionId,
                [EndingJson] = @EndingJson, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyFieldRuleBranchId] = @SurveyFieldRuleBranchId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyFieldRuleBranch>> GetByRulesAsync(
        IReadOnlyList<int> surveyFieldRuleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyFieldRuleIds);
        if (surveyFieldRuleIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyFieldRuleBranch>(
            Select + @" WHERE [SurveyFieldRuleId] IN @Ids AND [IsDeleted] = 0
                ORDER BY [SurveyFieldRuleId], [SurveyFieldRuleBranchId]",
            new { Ids = surveyFieldRuleIds },
            cancellationToken).ConfigureAwait(false);
    }
}
