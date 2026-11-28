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
/// Dapper access to <c>dbo.SurveyType</c>. The table is legacy: <c>varchar</c> text columns and its own identity
/// column, which the base reads as <c>$IDENTITY</c>.
/// </summary>
public sealed class SurveyTypeRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyType>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), ISurveyTypeRepository
{
    private const int NameLength = 250;

    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyTypeId], [Name], [Description], [DepartmentId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyType]";

    protected override string TableName => "SurveyType";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "VARCHAR(250)"),
        Column("Description", e => e.Description, "VARCHAR(250)"),
        Column("DepartmentId", e => e.DepartmentId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyType]
                ([Name], [Description], [DepartmentId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @Description, @DepartmentId, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyType]
            SET [Name] = @Name, [Description] = @Description, [DepartmentId] = @DepartmentId,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyTypeId] = @SurveyTypeId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyType>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<SurveyType>(
            Select + " WHERE [IsDeleted] = 0 AND [DepartmentId] IN @DepartmentIds ORDER BY [SurveyTypeId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        // The column is varchar: an ANSI parameter keeps the comparison on the column's type (and its index).
        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[SurveyType]
                WHERE [DepartmentId] = @DepartmentId AND [Name] = @Name AND [IsDeleted] = 0 AND [SurveyTypeId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new
            {
                DepartmentId = departmentId,
                Name = new DbString { Value = name, IsAnsi = true, Length = NameLength },
                ExcludeId = excludeId
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveSubTypesAsync(IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyTypeIds);
        if (surveyTypeIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            "SELECT DISTINCT [SurveyTypeId] FROM [dbo].[SurveySubType] WHERE [SurveyTypeId] IN @Ids AND [IsDeleted] = 0",
            new { Ids = surveyTypeIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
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
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(
        IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(surveyTypeIds);
        if (surveyTypeIds.Count == 0)
        {
            return [];
        }

        const string sql = @"
            SELECT t.[SurveyTypeId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[SurveySubType] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveySubTypeId] = t.[SurveySubTypeId] AND s.[IsDeleted] = 0
            WHERE t.[SurveyTypeId] IN @Ids
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { Ids = surveyTypeIds }, cancellationToken).ConfigureAwait(false);
    }

}
