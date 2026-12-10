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
/// Dapper access to <c>dbo.Question</c>. The table is legacy: <c>nvarchar</c> text columns (plus an unused <c>LanguageMetadata</c>) and its own identity
/// column, which the base reads as <c>$IDENTITY</c>.
/// </summary>
public sealed class QuestionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<Question>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), IQuestionRepository
{
    /// <summary>The code group whose codes are the question types.</summary>
    private const string QuestionTypeGroupName = "QuestionTypeId";

    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [QuestionId], [Name], [QuestionTypeId], [DepartmentId], [LanguageMetadata], [Settings],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[Question]";

    protected override string TableName => "Question";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "NVARCHAR(512)"),
        Column("QuestionTypeId", e => e.QuestionTypeId),
        Column("DepartmentId", e => e.DepartmentId),
        Column("LanguageMetadata", e => e.LanguageMetadata, "NVARCHAR(MAX)"),
        Column("Settings", e => e.Settings, "NVARCHAR(MAX)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[Question]
                ([Name], [QuestionTypeId], [DepartmentId], [LanguageMetadata], [Settings], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @QuestionTypeId, @DepartmentId, @LanguageMetadata, @Settings, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[Question]
            SET [Name] = @Name, [QuestionTypeId] = @QuestionTypeId, [DepartmentId] = @DepartmentId, [LanguageMetadata] = @LanguageMetadata,
                [Settings] = @Settings, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [QuestionId] = @QuestionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Question>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<Question>(
            Select + " WHERE [IsDeleted] = 0 AND [DepartmentId] IN @DepartmentIds ORDER BY [Name], [QuestionId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(string name, int departmentId, int questionTypeId, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Question]
                WHERE [DepartmentId] = @DepartmentId AND [QuestionTypeId] = @QuestionTypeId AND [Name] = @Name
                  AND [IsDeleted] = 0 AND [QuestionId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new
            {
                DepartmentId = departmentId,
                QuestionTypeId = questionTypeId,
                Name = name,
                ExcludeId = excludeId
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveSurveyTemplatesAsync(IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        if (questionIds.Count == 0)
        {
            return [];
        }

        // A deleted survey leaves its rows active; they hold nothing.
        const string sql = @"
            SELECT DISTINCT t.[QuestionId]
            FROM [dbo].[SurveyTemplate] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE t.[QuestionId] IN @Ids AND t.[IsDeleted] = 0";

        return await QueryAsync<int>(sql, new { Ids = questionIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> LockAsync(int questionId, CancellationToken cancellationToken = default)
    {
        // Runs on the transaction's connection (the read helper enlists), so the lock lasts until it ends.
        const string sql = @"
            SELECT [QuestionId] FROM [dbo].[Question] WITH (UPDLOCK, ROWLOCK) WHERE [QuestionId] = @QuestionId AND [IsDeleted] = 0";

        return await QueryFirstOrDefaultAsync<int?>(sql, new { QuestionId = questionId }, cancellationToken).ConfigureAwait(false) is not null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(
        IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        if (questionIds.Count == 0)
        {
            return [];
        }

        // A removed survey question still counts while the survey has answers to the question.
        // DISTINCT: legacy data may hold a question twice on one survey.
        const string sql = @"
            SELECT DISTINCT t.[QuestionId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[SurveyTemplate] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE t.[QuestionId] IN @Ids
              AND (t.[IsDeleted] = 0
                   OR EXISTS (
                       SELECT 1 FROM [dbo].[SurveyResponseAnswer] a
                       INNER JOIN [dbo].[SurveyResponse] r ON r.[SurveyResponseId] = a.[SurveyResponseId] AND r.[IsDeleted] = 0
                       WHERE a.[QuestionId] = t.[QuestionId] AND r.[SurveyId] = s.[SurveyId] AND a.[IsDeleted] = 0))
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { Ids = questionIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Question]
                WHERE [QuestionId] = @QuestionId AND [DepartmentId] IN @DepartmentIds AND [IsDeleted] = 0
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { QuestionId = questionId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionType>> GetQuestionTypesAsync(CancellationToken cancellationToken = default)
    {
        // Code.Name and CodeGroup.Name are varchar: the group name goes as an ANSI parameter so the comparison stays on the column's type.
        const string sql = @"
            SELECT c.[CodeId], c.[Name]
            FROM [dbo].[Code] c
            INNER JOIN [dbo].[CodeGroup] g ON g.[CodeGroupId] = c.[CodeGroupId]
            WHERE g.[Name] = @GroupName AND g.[IsDeleted] = 0 AND c.[IsDeleted] = 0
            ORDER BY c.[DisplayOrder], c.[Name], c.[CodeId]";

        return await QueryAsync<QuestionType>(
            sql,
            new { GroupName = new DbString { Value = QuestionTypeGroupName, IsAnsi = true, Length = 100 } },
            cancellationToken).ConfigureAwait(false);
    }
}
