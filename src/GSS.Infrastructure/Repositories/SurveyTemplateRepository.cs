using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyTemplate</c> (a legacy table plus the <c>LayoutRow</c> column).
/// </summary>
public sealed class SurveyTemplateRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyTemplate>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), ISurveyTemplateRepository
{
    /// <summary>Every read of the entity starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyTemplateId], [SurveyId], [QuestionId], [IsMandatory], [IsConditional], [QuestionOrder], [Remarks],
               [SectionId], [LayoutRow], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyTemplate]";

    /// <summary>A question with its type's name; a left join, so a legacy type code that is gone leaves the name empty.</summary>
    private const string QuestionSelect = @"
        SELECT q.[QuestionId], q.[Name], q.[QuestionTypeId], ISNULL(c.[Name], '') AS [QuestionTypeName],
               q.[DepartmentId], q.[IsDeleted], q.[LanguageMetadata], q.[Settings]
        FROM [dbo].[Question] q
        LEFT JOIN [dbo].[Code] c ON c.[CodeId] = q.[QuestionTypeId]";

    // One list per writer of the table, so no write puts back an older value of another's columns.
    private static readonly string[] SettingsColumns = ["IsMandatory", "Remarks"];
    private static readonly string[] OrderColumns = ["QuestionOrder"];
    private static readonly string[] LayoutColumns = ["QuestionOrder", "SectionId", "LayoutRow"];

    protected override string TableName => "SurveyTemplate";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("QuestionId", e => e.QuestionId),
        Column("IsMandatory", e => e.IsMandatory),
        Column("IsConditional", e => e.IsConditional),
        Column("QuestionOrder", e => e.QuestionOrder),
        Column("Remarks", e => e.Remarks, "VARCHAR(250)"),
        Column("SectionId", e => e.SectionId),
        Column("LayoutRow", e => e.LayoutRow)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyTemplate]
                ([SurveyId], [QuestionId], [IsMandatory], [IsConditional], [QuestionOrder], [Remarks], [SectionId], [LayoutRow],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @QuestionId, @IsMandatory, @IsConditional, @QuestionOrder, @Remarks, @SectionId, @LayoutRow,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyTemplate]
            SET [SurveyId] = @SurveyId, [QuestionId] = @QuestionId, [IsMandatory] = @IsMandatory, [IsConditional] = @IsConditional,
                [QuestionOrder] = @QuestionOrder, [Remarks] = @Remarks, [SectionId] = @SectionId, [LayoutRow] = @LayoutRow,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyTemplateId] = @SurveyTemplateId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<bool> UpdateSettingsAsync(SurveyTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        return UpdateColumnsAsync([template], SettingsColumns, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> UpdateOrderAsync(IReadOnlyList<SurveyTemplate> templates, CancellationToken cancellationToken = default)
    {
        return UpdateColumnsAsync(templates, OrderColumns, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> UpdateLayoutAsync(IReadOnlyList<SurveyTemplate> templates, CancellationToken cancellationToken = default)
    {
        return UpdateColumnsAsync(templates, LayoutColumns, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyTemplate>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyTemplate>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [QuestionOrder], [SurveyTemplateId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> BelongsToSurveyAsync(int surveyTemplateId, int surveyId, CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveyTemplate] WHERE [SurveyTemplateId] = @SurveyTemplateId AND [SurveyId] = @SurveyId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveyTemplateId = surveyTemplateId, SurveyId = surveyId }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyQuestionInfo>> GetAvailableQuestionsAsync(
        int surveyId, int departmentId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyQuestionInfo>(
            QuestionSelect + @"
                WHERE q.[DepartmentId] = @DepartmentId AND q.[IsDeleted] = 0
                  AND NOT EXISTS (SELECT 1 FROM [dbo].[SurveyTemplate] t
                                  WHERE t.[QuestionId] = q.[QuestionId] AND t.[SurveyId] = @SurveyId AND t.[IsDeleted] = 0)
                ORDER BY q.[Name], q.[QuestionId]",
            new { SurveyId = surveyId, DepartmentId = departmentId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyQuestionInfo>> GetQuestionInfosAsync(
        IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        if (questionIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyQuestionInfo>(
            QuestionSelect + " WHERE q.[QuestionId] IN @Ids",
            new { Ids = questionIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionOption>> GetQuestionOptionsAsync(
        IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        if (questionIds.Count == 0)
        {
            return [];
        }

        const string sql = @"
            SELECT qr.[QuestionId], qr.[ResponseId], r.[Name], qr.[DisplayOrder], r.[LanguageMetadata]
            FROM [dbo].[QuestionResponse] qr
            INNER JOIN [dbo].[Response] r ON r.[ResponseId] = qr.[ResponseId] AND r.[IsDeleted] = 0
            WHERE qr.[QuestionId] IN @Ids AND qr.[IsDeleted] = 0
            ORDER BY qr.[QuestionId], qr.[DisplayOrder], qr.[QuestionResponseId]";

        return await QueryAsync<QuestionOption>(sql, new { Ids = questionIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> FindRuleNamesUsingQuestionAsync(
        int surveyId, int questionId, CancellationToken cancellationToken = default)
    {
        const string sql = @"
            SELECT r.[Name]
            FROM [dbo].[SurveyFieldRule] r
            WHERE r.[SurveyId] = @SurveyId AND r.[IsDeleted] = 0
              AND (EXISTS (SELECT 1 FROM [dbo].[SurveyFieldRuleCondition] c
                           WHERE c.[SurveyFieldRuleId] = r.[SurveyFieldRuleId] AND c.[QuestionId] = @QuestionId AND c.[IsDeleted] = 0)
                OR EXISTS (SELECT 1 FROM [dbo].[SurveyFieldRuleAction] a
                           WHERE a.[SurveyFieldRuleId] = r.[SurveyFieldRuleId] AND a.[QuestionId] = @QuestionId AND a.[IsDeleted] = 0))
            ORDER BY r.[Name], r.[SurveyFieldRuleId]";

        return QueryAsync<string>(sql, new { SurveyId = surveyId, QuestionId = questionId }, cancellationToken);
    }
}
