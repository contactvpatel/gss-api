using Dapper;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.RegularExpression</c>. The table is legacy: <c>varchar</c> name, description and pattern,
/// an <c>nvarchar</c> validation message and its own identity column, which the base reads as <c>$IDENTITY</c>.
/// </summary>
public sealed class RegularExpressionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<RegularExpression>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), IRegularExpressionRepository
{
    private const int NameLength = 100;

    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [RegularExpressionId], [Name], [Description], [Pattern], [ValidationMessage], [LanguageMetadata],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[RegularExpression]";

    protected override string TableName => "RegularExpression";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "VARCHAR(100)"),
        Column("Description", e => e.Description, "VARCHAR(500)"),
        Column("Pattern", e => e.Pattern, "VARCHAR(500)"),
        Column("ValidationMessage", e => e.ValidationMessage, "NVARCHAR(500)"),
        Column("LanguageMetadata", e => e.LanguageMetadata, "NVARCHAR(MAX)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[RegularExpression]
                ([Name], [Description], [Pattern], [ValidationMessage], [LanguageMetadata], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @Description, @Pattern, @ValidationMessage, @LanguageMetadata, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[RegularExpression]
            SET [Name] = @Name, [Description] = @Description, [Pattern] = @Pattern, [ValidationMessage] = @ValidationMessage,
                [LanguageMetadata] = @LanguageMetadata, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [RegularExpressionId] = @RegularExpressionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(string name, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        // The column is varchar: an ANSI parameter keeps the comparison on the column's type.
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[RegularExpression]
                WHERE [Name] = @Name AND [IsDeleted] = 0 AND [RegularExpressionId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new { Name = new DbString { Value = name, IsAnsi = true, Length = NameLength }, ExcludeId = excludeId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsInUseAsync(IReadOnlyList<int> regularExpressionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(regularExpressionIds);
        if (regularExpressionIds.Count == 0)
        {
            return [];
        }

        // Only validations of a question on a live survey count: deleting a survey leaves its rows active.
        const string sql = @"
            SELECT DISTINCT v.[RegularExpressionId]
            FROM [dbo].[SurveyTemplateRegularExpression] v
            INNER JOIN [dbo].[SurveyTemplate] t ON t.[SurveyTemplateId] = v.[SurveyTemplateId] AND t.[IsDeleted] = 0
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE v.[RegularExpressionId] IN @Ids AND v.[IsDeleted] = 0";

        return await QueryAsync<int>(sql, new { Ids = regularExpressionIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(
        IReadOnlyList<int> regularExpressionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(regularExpressionIds);
        if (regularExpressionIds.Count == 0)
        {
            return [];
        }

        // DISTINCT: a survey can validate several questions with one expression.
        const string sql = @"
            SELECT DISTINCT v.[RegularExpressionId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[SurveyTemplateRegularExpression] v
            INNER JOIN [dbo].[SurveyTemplate] t ON t.[SurveyTemplateId] = v.[SurveyTemplateId] AND t.[IsDeleted] = 0
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE v.[RegularExpressionId] IN @Ids AND v.[IsDeleted] = 0
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { Ids = regularExpressionIds }, cancellationToken).ConfigureAwait(false);
    }

}
