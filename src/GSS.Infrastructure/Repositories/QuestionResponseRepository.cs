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
