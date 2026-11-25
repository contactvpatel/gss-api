using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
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
