using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveySchedule</c>.
/// </summary>
public sealed class SurveyScheduleRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveySchedule>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyScheduleRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyScheduleId], [SurveyId], [GeoLevelId], [StartDate], [EndDate], [SurveyFrequencyTypeId], [AllowOnDemandSurveyCreation],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveySchedule]";

    protected override string TableName => "SurveySchedule";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("GeoLevelId", e => e.GeoLevelId),
        Column("StartDate", e => e.StartDate, "DATE"),
        Column("EndDate", e => e.EndDate, "DATE"),
        Column("SurveyFrequencyTypeId", e => e.SurveyFrequencyTypeId),
        Column("AllowOnDemandSurveyCreation", e => e.AllowOnDemandSurveyCreation)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveySchedule]
                ([SurveyId], [GeoLevelId], [StartDate], [EndDate], [SurveyFrequencyTypeId], [AllowOnDemandSurveyCreation],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @GeoLevelId, @StartDate, @EndDate, @SurveyFrequencyTypeId, @AllowOnDemandSurveyCreation,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveySchedule]
            SET [SurveyId] = @SurveyId, [GeoLevelId] = @GeoLevelId, [StartDate] = @StartDate, [EndDate] = @EndDate, [SurveyFrequencyTypeId] = @SurveyFrequencyTypeId, [AllowOnDemandSurveyCreation] = @AllowOnDemandSurveyCreation,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyScheduleId] = @SurveyScheduleId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveySchedule>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveySchedule>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [SurveyScheduleId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }
}
