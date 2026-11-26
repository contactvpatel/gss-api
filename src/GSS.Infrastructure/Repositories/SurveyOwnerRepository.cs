using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyOwner</c>.
/// </summary>
public sealed class SurveyOwnerRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyOwner>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyOwnerRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyOwnerId], [SurveyId], [SurveyOwnerTypeId], [RoleId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyOwner]";

    protected override string TableName => "SurveyOwner";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("SurveyOwnerTypeId", e => e.SurveyOwnerTypeId),
        Column("RoleId", e => e.RoleId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyOwner]
                ([SurveyId], [SurveyOwnerTypeId], [RoleId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @SurveyOwnerTypeId, @RoleId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyOwner]
            SET [SurveyId] = @SurveyId, [SurveyOwnerTypeId] = @SurveyOwnerTypeId, [RoleId] = @RoleId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyOwnerId] = @SurveyOwnerId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyOwner>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyOwner>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [SurveyOwnerId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }
}
