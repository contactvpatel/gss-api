using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyTemplateRegularExpression</c>.
/// </summary>
public sealed class SurveyTemplateRegularExpressionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyTemplateRegularExpression>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyTemplateRegularExpressionRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyTemplateRegularExpressionId], [SurveyTemplateId], [RegularExpressionId], [ValidationMessage],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyTemplateRegularExpression]";

    protected override string TableName => "SurveyTemplateRegularExpression";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyTemplateId", e => e.SurveyTemplateId),
        Column("RegularExpressionId", e => e.RegularExpressionId),
        Column("ValidationMessage", e => e.ValidationMessage, "NVARCHAR(500)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyTemplateRegularExpression]
                ([SurveyTemplateId], [RegularExpressionId], [ValidationMessage], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyTemplateId, @RegularExpressionId, @ValidationMessage, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyTemplateRegularExpression]
            SET [SurveyTemplateId] = @SurveyTemplateId, [RegularExpressionId] = @RegularExpressionId,
                [ValidationMessage] = @ValidationMessage, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyTemplateRegularExpressionId] = @SurveyTemplateRegularExpressionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyTemplateRegularExpression>> GetByTemplatesAsync(
        IReadOnlyList<int> surveyTemplateIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyTemplateIds);
        if (surveyTemplateIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyTemplateRegularExpression>(
            Select + @" WHERE [SurveyTemplateId] IN @Ids AND [IsDeleted] = 0
                ORDER BY [SurveyTemplateId], [SurveyTemplateRegularExpressionId]",
            new { Ids = surveyTemplateIds },
            cancellationToken).ConfigureAwait(false);
    }
}
