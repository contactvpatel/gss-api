using Dapper;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveySubType</c>. The table is legacy: <c>varchar</c> text columns and its own identity
/// column, which the base reads as <c>$IDENTITY</c>.
/// </summary>
public sealed class SurveySubTypeRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveySubType>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), ISurveySubTypeRepository
{
    private const int NameLength = 200;

    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveySubTypeId], [SurveyTypeId], [Name], [Description],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveySubType]";

    /// <summary>List read: the columns plus the parent survey type's name.</summary>
    private const string ListSelect = @"
        SELECT s.[SurveySubTypeId], s.[SurveyTypeId], s.[Name], s.[Description],
               s.[IsDeleted], s.[Created], s.[CreatedBy], s.[LastUpdated], s.[LastUpdatedBy],
               st.[Name] AS [SurveyTypeName]
        FROM [dbo].[SurveySubType] s
        INNER JOIN [dbo].[SurveyType] st ON st.[SurveyTypeId] = s.[SurveyTypeId]";

    /// <summary>Survey types owned by the departments (<c>@DepartmentIds</c>); deleted types keep showing their sub-types, as in the legacy app.</summary>
    private const string InDepartments = @"[SurveyTypeId] IN (SELECT [SurveyTypeId] FROM [dbo].[SurveyType] WHERE [DepartmentId] IN @DepartmentIds)";

    protected override string TableName => "SurveySubType";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyTypeId", e => e.SurveyTypeId),
        Column("Name", e => e.Name, "VARCHAR(200)"),
        Column("Description", e => e.Description, "VARCHAR(500)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveySubType]
                ([SurveyTypeId], [Name], [Description], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyTypeId, @Name, @Description, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveySubType]
            SET [SurveyTypeId] = @SurveyTypeId, [Name] = @Name, [Description] = @Description,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveySubTypeId] = @SurveySubTypeId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveySubType>> GetByDepartmentsAsync(
        IReadOnlyList<int> departmentIds, int? surveyTypeId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        // Joined for the survey type's name; deleted types keep showing their sub-types, as in the legacy app.
        const string byDepartments = ListSelect + " WHERE s.[IsDeleted] = 0 AND st.[DepartmentId] IN @DepartmentIds";
        const string byDepartmentsAndType = byDepartments + " AND s.[SurveyTypeId] = @SurveyTypeId";

        return await QueryAsync<SurveySubType>(
            (surveyTypeId is null ? byDepartments : byDepartmentsAndType) + " ORDER BY s.[SurveySubTypeId]",
            new { DepartmentIds = departmentIds, SurveyTypeId = surveyTypeId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(string name, int surveyTypeId, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        // The column is varchar: an ANSI parameter keeps the comparison on the column's type (and its index).
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveySubType]
                WHERE [SurveyTypeId] = @SurveyTypeId AND [Name] = @Name AND [IsDeleted] = 0 AND [SurveySubTypeId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new
            {
                SurveyTypeId = surveyTypeId,
                Name = new DbString { Value = name, IsAnsi = true, Length = NameLength },
                ExcludeId = excludeId
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindActiveSurveyTypeIdsAsync(IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyTypeIds);
        if (surveyTypeIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            "SELECT [SurveyTypeId] FROM [dbo].[SurveyType] WHERE [SurveyTypeId] IN @Ids AND [IsDeleted] = 0",
            new { Ids = surveyTypeIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveSurveysAsync(IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveySubTypeIds);
        if (surveySubTypeIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            "SELECT DISTINCT [SurveySubTypeId] FROM [dbo].[Survey] WHERE [SurveySubTypeId] IN @Ids AND [IsDeleted] = 0",
            new { Ids = surveySubTypeIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsSurveyTypeInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveyType]
                WHERE [SurveyTypeId] = @SurveyTypeId AND [DepartmentId] IN @DepartmentIds AND [IsDeleted] = 0
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveyTypeId = surveyTypeId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int surveySubTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveySubType]
                WHERE [SurveySubTypeId] = @SurveySubTypeId AND " + InDepartments + @"
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SurveySubTypeId = surveySubTypeId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(
        IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveySubTypeIds);
        if (surveySubTypeIds.Count == 0)
        {
            return [];
        }

        const string sql = @"
            SELECT s.[SurveySubTypeId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[Survey] s
            WHERE s.[SurveySubTypeId] IN @Ids AND s.[IsDeleted] = 0
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { Ids = surveySubTypeIds }, cancellationToken).ConfigureAwait(false);
    }

}
