using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.Survey</c> (<c>nvarchar</c> text columns, legacy audit columns, its own identity column).
/// </summary>
public sealed class SurveyRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<Survey>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), ISurveyRepository
{
    /// <summary>Every read of the entity starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyId], [Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId],
               [SurveyAnonymousTypeId], [IsActive], [EnableMultiLanguage], [PrimaryLanguageId], [LanguageMetadata],
               [AllowDeletedQuestionResponseInDataDump], [ShowSectionsAsSteps], [ShowQuestionsSideBySide], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[Survey]";

    /// <summary>
    /// List and detail reads: the columns plus the sub-type's and assignment type's names. Left joins, so a survey with
    /// legacy references still shows.
    /// </summary>
    private const string JoinedSelect = @"
        SELECT s.[SurveyId], s.[Name], s.[Description], s.[SurveySubTypeId], s.[DepartmentId], s.[SurveyAssignmentTypeId],
               s.[SurveyAnonymousTypeId], s.[IsActive], s.[EnableMultiLanguage], s.[PrimaryLanguageId], s.[LanguageMetadata],
               s.[AllowDeletedQuestionResponseInDataDump], s.[ShowSectionsAsSteps], s.[ShowQuestionsSideBySide], s.[IsDeleted], s.[Created], s.[CreatedBy], s.[LastUpdated], s.[LastUpdatedBy],
               st.[SurveyTypeId], st.[Name] AS [SurveySubTypeName], c.[Name] AS [AssignmentTypeName],
               CAST(CASE WHEN EXISTS (SELECT 1 FROM [dbo].[SurveyShareLink] l WHERE l.[SurveyId] = s.[SurveyId] AND l.[IsDeleted] = 0) THEN 1 ELSE 0 END AS bit) AS [HasShareLinks]
        FROM [dbo].[Survey] s
        LEFT JOIN [dbo].[SurveySubType] st ON st.[SurveySubTypeId] = s.[SurveySubTypeId]
        LEFT JOIN [dbo].[Code] c ON c.[CodeId] = s.[SurveyAssignmentTypeId]";

    /// <summary>
    /// What an update writes. <c>IsActive</c> and the language columns are left out: publishing and the languages step
    /// own them, and the legacy app switches them while a basic information update may hold older values.
    /// </summary>
    private static readonly string[] BasicInfoColumns =
    [
        "Name", "Description", "SurveySubTypeId", "DepartmentId", "SurveyAssignmentTypeId", "SurveyAnonymousTypeId",
        "AllowDeletedQuestionResponseInDataDump", "ShowSectionsAsSteps", "ShowQuestionsSideBySide"
    ];

    private static readonly string[] LanguageColumns = ["EnableMultiLanguage", "PrimaryLanguageId", "LanguageMetadata"];

    private static readonly string[] ActiveColumns = ["IsActive"];

    protected override string TableName => "Survey";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "NVARCHAR(250)"),
        Column("Description", e => e.Description, "NVARCHAR(512)"),
        Column("SurveySubTypeId", e => e.SurveySubTypeId),
        Column("DepartmentId", e => e.DepartmentId),
        Column("SurveyAssignmentTypeId", e => e.SurveyAssignmentTypeId),
        Column("SurveyAnonymousTypeId", e => e.SurveyAnonymousTypeId),
        Column("IsActive", e => e.IsActive),
        Column("EnableMultiLanguage", e => e.EnableMultiLanguage),
        Column("PrimaryLanguageId", e => e.PrimaryLanguageId),
        Column("LanguageMetadata", e => e.LanguageMetadata, "NVARCHAR(MAX)"),
        Column("AllowDeletedQuestionResponseInDataDump", e => e.AllowDeletedQuestionResponseInDataDump),
        Column("ShowSectionsAsSteps", e => e.ShowSectionsAsSteps),
        Column("ShowQuestionsSideBySide", e => e.ShowQuestionsSideBySide)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [SurveyAnonymousTypeId],
                 [IsActive], [EnableMultiLanguage], [PrimaryLanguageId], [LanguageMetadata], [AllowDeletedQuestionResponseInDataDump],
                 [ShowSectionsAsSteps], [ShowQuestionsSideBySide], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @Description, @SurveySubTypeId, @DepartmentId, @SurveyAssignmentTypeId, @SurveyAnonymousTypeId,
                 @IsActive, @EnableMultiLanguage, @PrimaryLanguageId, @LanguageMetadata, @AllowDeletedQuestionResponseInDataDump,
                 @ShowSectionsAsSteps, @ShowQuestionsSideBySide, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[Survey]
            SET [Name] = @Name, [Description] = @Description, [SurveySubTypeId] = @SurveySubTypeId, [DepartmentId] = @DepartmentId,
                [SurveyAssignmentTypeId] = @SurveyAssignmentTypeId, [SurveyAnonymousTypeId] = @SurveyAnonymousTypeId,
                [AllowDeletedQuestionResponseInDataDump] = @AllowDeletedQuestionResponseInDataDump,
                [ShowSectionsAsSteps] = @ShowSectionsAsSteps,
                [ShowQuestionsSideBySide] = @ShowQuestionsSideBySide,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public override Task<bool> UpdateRangeAsync(IReadOnlyList<Survey> entities, CancellationToken cancellationToken = default)
    {
        return UpdateColumnsAsync(entities, BasicInfoColumns, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> UpdateLanguagesAsync(Survey survey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        return UpdateColumnsAsync([survey], LanguageColumns, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> UpdateActiveAsync(Survey survey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);
        return UpdateColumnsAsync([survey], ActiveColumns, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<SurveyStepCounts> GetStepCountsAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        // Names are literals: Code and CodeGroup names are varchar, and an nvarchar parameter would convert them.
        const string sql = @"
            SELECT
                (SELECT COUNT(*) FROM [dbo].[SurveySchedule] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0) AS [Schedules],
                (SELECT COUNT(*) FROM [dbo].[SurveyOwner] o
                 INNER JOIN [dbo].[Code] c ON c.[CodeId] = o.[SurveyOwnerTypeId]
                 INNER JOIN [dbo].[CodeGroup] g ON g.[CodeGroupId] = c.[CodeGroupId]
                 WHERE o.[SurveyId] = @SurveyId AND o.[IsDeleted] = 0
                   AND g.[Name] = 'SurveyOwnerTypeId' AND c.[Name] = 'Primary') AS [PrimaryOwners],
                (SELECT COUNT(*) FROM [dbo].[SurveyEntity] WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0) AS [CoverageRows]";

        var counts = await QueryFirstOrDefaultAsync<SurveyStepCounts>(sql, new { SurveyId = surveyId }, cancellationToken)
            .ConfigureAwait(false);
        return counts ?? new SurveyStepCounts();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Survey>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<Survey>(
            JoinedSelect + " WHERE s.[IsDeleted] = 0 AND s.[DepartmentId] IN @DepartmentIds ORDER BY s.[Name], s.[SurveyId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Survey?> GetDetailAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryFirstOrDefaultAsync<Survey>(
            JoinedSelect + " WHERE s.[SurveyId] = @SurveyId AND s.[IsDeleted] = 0",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int surveyId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Survey] WHERE [SurveyId] = @SurveyId AND [DepartmentId] IN @DepartmentIds
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveyId = surveyId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> LockAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        // Runs on the transaction's connection (the read helper enlists), so the lock lasts until it ends.
        const string sql = @"
            SELECT [SurveyId] FROM [dbo].[Survey] WITH (UPDLOCK, ROWLOCK) WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0";

        return await QueryFirstOrDefaultAsync<int?>(sql, new { SurveyId = surveyId }, cancellationToken).ConfigureAwait(false) is not null;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyCode>> GetCodesAsync(CancellationToken cancellationToken = default)
    {
        // Group names are literals: Code and CodeGroup names are varchar, and an nvarchar parameter would convert them.
        const string sql = @"
            SELECT g.[Name] AS [GroupName], c.[CodeId], c.[Name], c.[DisplayOrder]
            FROM [dbo].[Code] c
            INNER JOIN [dbo].[CodeGroup] g ON g.[CodeGroupId] = c.[CodeGroupId]
            WHERE g.[Name] IN ('SurveyAssignmentTypeId', 'SurveyAnonymousTypeId', 'PrimaryLanguageId', 'SurveyFrequencyTypeId',
                               'SurveyOwnerTypeId', 'ActionId', 'LogicalOperatorId', 'ComparisonOperatorId')
              AND g.[IsDeleted] = 0 AND c.[IsDeleted] = 0
            ORDER BY g.[Name], c.[DisplayOrder], c.[CodeId]";

        return QueryAsync<SurveyCode>(sql, cancellationToken: cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveySubTypeOwner>> FindActiveSubTypeOwnersAsync(
        IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveySubTypeIds);
        if (surveySubTypeIds.Count == 0)
        {
            return [];
        }

        const string sql = @"
            SELECT s.[SurveySubTypeId], t.[DepartmentId]
            FROM [dbo].[SurveySubType] s
            INNER JOIN [dbo].[SurveyType] t ON t.[SurveyTypeId] = s.[SurveyTypeId]
            WHERE s.[SurveySubTypeId] IN @Ids AND s.[IsDeleted] = 0 AND t.[IsDeleted] = 0";

        return await QueryAsync<SurveySubTypeOwner>(sql, new { Ids = surveySubTypeIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveQuestionsAsync(
        IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyIds);
        if (surveyIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            "SELECT DISTINCT [SurveyId] FROM [dbo].[SurveyTemplate] WHERE [SurveyId] IN @Ids AND [IsDeleted] = 0",
            new { Ids = surveyIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyActivity>> GetActivityAsync(
        IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyIds);
        if (surveyIds.Count == 0)
        {
            return [];
        }

        // A submission counts as collected answers; the legacy app writes them.
        const string sql = @"
            SELECT s.[SurveyId], x.[IsAssigned], x.[IsAnswered]
            FROM [dbo].[Survey] s
            CROSS APPLY (
                SELECT
                    CAST(CASE WHEN EXISTS (
                        SELECT 1 FROM [dbo].[SurveyAssignment] WHERE [SurveyId] = s.[SurveyId] AND [IsDeleted] = 0
                    ) THEN 1 ELSE 0 END AS BIT) AS [IsAssigned],
                    CAST(CASE WHEN EXISTS (
                        SELECT 1 FROM [dbo].[SurveyResponse] WHERE [SurveyId] = s.[SurveyId] AND [IsDeleted] = 0
                    ) THEN 1 ELSE 0 END AS BIT) AS [IsAnswered]) x
            WHERE s.[SurveyId] IN @Ids AND s.[IsDeleted] = 0 AND (x.[IsAssigned] = 1 OR x.[IsAnswered] = 1)";

        return await QueryAsync<SurveyActivity>(sql, new { Ids = surveyIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithCoverageAsync(
        IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyIds);
        if (surveyIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            "SELECT DISTINCT [SurveyId] FROM [dbo].[SurveyEntity] WHERE [SurveyId] IN @Ids AND [IsDeleted] = 0",
            new { Ids = surveyIds },
            cancellationToken).ConfigureAwait(false);
    }
}
