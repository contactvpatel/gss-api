using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.Section</c>. The table is legacy: <c>nvarchar</c> text columns (plus <c>LanguageMetadata</c>, the translations as JSON) and its own identity
/// column, which the base reads as <c>$IDENTITY</c>.
/// </summary>
public sealed class SectionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<Section>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), ISectionRepository
{

    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SectionId], [Name], [Description], [DepartmentId], [LanguageMetadata],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[Section]";

    protected override string TableName => "Section";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "NVARCHAR(250)"),
        Column("Description", e => e.Description, "NVARCHAR(1000)"),
        Column("DepartmentId", e => e.DepartmentId),
        Column("LanguageMetadata", e => e.LanguageMetadata, "NVARCHAR(MAX)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[Section]
                ([Name], [Description], [DepartmentId], [LanguageMetadata], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @Description, @DepartmentId, @LanguageMetadata, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[Section]
            SET [Name] = @Name, [Description] = @Description, [DepartmentId] = @DepartmentId, [LanguageMetadata] = @LanguageMetadata,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SectionId] = @SectionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Section>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<Section>(
            Select + " WHERE [IsDeleted] = 0 AND [DepartmentId] IN @DepartmentIds ORDER BY [SectionId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Section]
                WHERE [DepartmentId] = @DepartmentId AND [Name] = @Name AND [IsDeleted] = 0 AND [SectionId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new
            {
                DepartmentId = departmentId,
                Name = name,
                ExcludeId = excludeId
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveSurveyTemplatesAsync(IReadOnlyList<int> sectionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sectionIds);
        if (sectionIds.Count == 0)
        {
            return [];
        }

        // A deleted survey leaves its rows active; they hold nothing.
        const string sql = @"
            SELECT DISTINCT t.[SectionId]
            FROM [dbo].[SurveyTemplate] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE t.[SectionId] IN @Ids AND t.[IsDeleted] = 0";

        return await QueryAsync<int>(sql, new { Ids = sectionIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Section]
                WHERE [SectionId] = @SectionId AND [DepartmentId] IN @DepartmentIds AND [IsDeleted] = 0
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { SectionId = sectionId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(
        IReadOnlyList<int> sectionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sectionIds);
        if (sectionIds.Count == 0)
        {
            return [];
        }

        // DISTINCT: a section holds several questions of a survey.
        const string sql = @"
            SELECT DISTINCT t.[SectionId] AS [UsedId], s.[SurveyId], s.[Name] AS [SurveyName], s.[DepartmentId], s.[IsActive]
            FROM [dbo].[SurveyTemplate] t
            INNER JOIN [dbo].[Survey] s ON s.[SurveyId] = t.[SurveyId] AND s.[IsDeleted] = 0
            WHERE t.[SectionId] IN @Ids AND t.[IsDeleted] = 0
            ORDER BY s.[Name], s.[SurveyId]";

        return await QueryAsync<SurveyUsage>(sql, new { Ids = sectionIds }, cancellationToken).ConfigureAwait(false);
    }

}
