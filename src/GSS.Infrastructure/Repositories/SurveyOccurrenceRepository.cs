using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyOccurrence</c>.
/// </summary>
public sealed class SurveyOccurrenceRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyOccurrence>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyOccurrenceRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyOccurrenceId], [SurveyAssignmentId], [SurveyEndDate], [SurveyDueDate], [SurveySubmittedDate],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyOccurrence]";

    private const string OfSurvey = @"
        [SurveyAssignmentId] IN (
            SELECT [SurveyAssignmentId] FROM [dbo].[SurveyAssignment] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0)
        AND [IsDeleted] = 0";

    protected override string TableName => "SurveyOccurrence";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyAssignmentId", e => e.SurveyAssignmentId),
        Column("SurveyEndDate", e => e.SurveyEndDate, "DATE"),
        Column("SurveyDueDate", e => e.SurveyDueDate, "DATE"),
        Column("SurveySubmittedDate", e => e.SurveySubmittedDate, "DATETIME2")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyOccurrence]
                ([SurveyAssignmentId], [SurveyEndDate], [SurveyDueDate], [SurveySubmittedDate],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyAssignmentId, @SurveyEndDate, @SurveyDueDate, @SurveySubmittedDate,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyOccurrence]
            SET [SurveyAssignmentId] = @SurveyAssignmentId, [SurveyEndDate] = @SurveyEndDate, [SurveyDueDate] = @SurveyDueDate, [SurveySubmittedDate] = @SurveySubmittedDate,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyOccurrenceId] = @SurveyOccurrenceId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyOccurrence>> GetBySurveyAsync(
        int surveyId, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyOccurrence>(
            Select + " WHERE [SurveyEndDate] BETWEEN @From AND @To AND " + OfSurvey + " ORDER BY [SurveyOccurrenceId]",
            new { SurveyId = surveyId, From = from, To = to },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DateTime>> GetEndDatesAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<DateTime>(
            "SELECT DISTINCT [SurveyEndDate] FROM [dbo].[SurveyOccurrence] WHERE " + OfSurvey + " ORDER BY [SurveyEndDate]",
            new { SurveyId = surveyId },
            cancellationToken);
    }
}
