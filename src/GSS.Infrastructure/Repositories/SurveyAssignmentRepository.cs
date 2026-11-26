using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyAssignment</c>.
/// </summary>
public sealed class SurveyAssignmentRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyAssignment>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyAssignmentRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyAssignmentId], [SurveyId], [GeoLevelId], [EntityId], [SurveyOwnerTypeId], [PositionId], [PersonId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyAssignment]";

    protected override string TableName => "SurveyAssignment";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("GeoLevelId", e => e.GeoLevelId),
        Column("EntityId", e => e.EntityId),
        Column("SurveyOwnerTypeId", e => e.SurveyOwnerTypeId),
        Column("PositionId", e => e.PositionId),
        Column("PersonId", e => e.PersonId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyAssignment]
                ([SurveyId], [GeoLevelId], [EntityId], [SurveyOwnerTypeId], [PositionId], [PersonId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @GeoLevelId, @EntityId, @SurveyOwnerTypeId, @PositionId, @PersonId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyAssignment]
            SET [SurveyId] = @SurveyId, [GeoLevelId] = @GeoLevelId, [EntityId] = @EntityId, [SurveyOwnerTypeId] = @SurveyOwnerTypeId, [PositionId] = @PositionId, [PersonId] = @PersonId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyAssignmentId] = @SurveyAssignmentId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyAssignment>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyAssignment>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [SurveyAssignmentId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }
}
