using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyAssignmentOwner</c>.
/// </summary>
public sealed class SurveyAssignmentOwnerRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyAssignmentOwner>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyAssignmentOwnerRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyAssignmentOwnerId], [SurveyAssignmentId], [SurveyOwnerTypeId], [PositionId], [PersonId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyAssignmentOwner]";

    private const string OfSurvey = @"
        [SurveyAssignmentId] IN (
            SELECT [SurveyAssignmentId] FROM [dbo].[SurveyAssignment] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0)
        AND [IsDeleted] = 0";

    protected override string TableName => "SurveyAssignmentOwner";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyAssignmentId", e => e.SurveyAssignmentId),
        Column("SurveyOwnerTypeId", e => e.SurveyOwnerTypeId),
        Column("PositionId", e => e.PositionId),
        Column("PersonId", e => e.PersonId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyAssignmentOwner]
                ([SurveyAssignmentId], [SurveyOwnerTypeId], [PositionId], [PersonId],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyAssignmentId, @SurveyOwnerTypeId, @PositionId, @PersonId,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyAssignmentOwner]
            SET [SurveyAssignmentId] = @SurveyAssignmentId, [SurveyOwnerTypeId] = @SurveyOwnerTypeId, [PositionId] = @PositionId, [PersonId] = @PersonId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyAssignmentOwnerId] = @SurveyAssignmentOwnerId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyAssignmentOwner>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyAssignmentOwner>(
            Select + " WHERE " + OfSurvey + " ORDER BY [SurveyAssignmentOwnerId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }
}
