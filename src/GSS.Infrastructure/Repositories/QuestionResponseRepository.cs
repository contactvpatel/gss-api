using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.QuestionResponse</c>.
/// </summary>
public sealed class QuestionResponseRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<QuestionResponse>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), IQuestionResponseRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [QuestionResponseId], [QuestionId], [ResponseId], [DisplayOrder],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[QuestionResponse]";

    protected override string TableName => "QuestionResponse";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("QuestionId", e => e.QuestionId),
        Column("ResponseId", e => e.ResponseId),
        Column("DisplayOrder", e => e.DisplayOrder)
    ];

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionResponse>> GetByQuestionAsync(int questionId, CancellationToken cancellationToken = default)
    {
        return await QueryAsync<QuestionResponse>(
            Select + " WHERE [IsDeleted] = 0 AND [QuestionId] = @QuestionId ORDER BY [DisplayOrder], [QuestionResponseId]",
            new { QuestionId = questionId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionResponse>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<QuestionResponse>(
            Select + @" WHERE [IsDeleted] = 0
                AND [QuestionId] IN (SELECT [QuestionId] FROM [dbo].[Question] WHERE [IsDeleted] = 0 AND [DepartmentId] IN @DepartmentIds)
                ORDER BY [QuestionId], [DisplayOrder], [QuestionResponseId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(int questionId, CancellationToken cancellationToken = default)
    {
        // A removed survey question still counts while the survey has answers to the question.
        // DISTINCT: legacy data may hold a question twice on one survey.
        const string sql = @"
            SELECT DISTINCT t.[QuestionId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[SurveyTemplate] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE t.[QuestionId] = @QuestionId
              AND (t.[IsDeleted] = 0
                   OR EXISTS (
                       SELECT 1 FROM [dbo].[SurveyResponseAnswer] a
                       INNER JOIN [dbo].[SurveyResponse] r ON r.[SurveyResponseId] = a.[SurveyResponseId] AND r.[IsDeleted] = 0
                       WHERE a.[QuestionId] = t.[QuestionId] AND r.[SurveyId] = s.[SurveyId] AND a.[IsDeleted] = 0))
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { QuestionId = questionId }, cancellationToken).ConfigureAwait(false);
    }

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[QuestionResponse]
                ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@QuestionId, @ResponseId, @DisplayOrder, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[QuestionResponse]
            SET [QuestionId] = @QuestionId, [ResponseId] = @ResponseId, [DisplayOrder] = @DisplayOrder,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [QuestionResponseId] = @QuestionResponseId AND [IsDeleted] = 0";
    }
}
