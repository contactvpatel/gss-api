using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyTheme</c>.
/// </summary>
public sealed class SurveyThemeRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyTheme>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyThemeRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyThemeId], [DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyTheme]";

    protected override string TableName => "SurveyTheme";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("DepartmentId", e => e.DepartmentId),
        Column("Name", e => e.Name, "NVARCHAR(100)"),
        Column("TokensJson", e => e.TokensJson),
        Column("LockedPathsJson", e => e.LockedPathsJson),
        Column("Version", e => e.Version)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyTheme]
                ([DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@DepartmentId, @Name, @TokensJson, @LockedPathsJson, @Version,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyTheme]
            SET [DepartmentId] = @DepartmentId, [Name] = @Name, [TokensJson] = @TokensJson,
                [LockedPathsJson] = @LockedPathsJson, [Version] = @Version,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyThemeId] = @SurveyThemeId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyTheme>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        return QueryAsync<SurveyTheme>(
            Select + @" WHERE [IsDeleted] = 0 AND ([DepartmentId] IS NULL OR [DepartmentId] IN @DepartmentIds)
                ORDER BY CASE WHEN [DepartmentId] IS NULL THEN 0 ELSE 1 END, [Name], [SurveyThemeId]",
            new { DepartmentIds = departmentIds },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(
        int departmentId, string name, int? exceptSurveyThemeId, CancellationToken cancellationToken = default)
    {
        var found = await QueryFirstOrDefaultAsync<int?>(
            @"SELECT TOP (1) [SurveyThemeId] FROM [dbo].[SurveyTheme]
              WHERE [DepartmentId] = @DepartmentId AND [Name] = @Name AND [IsDeleted] = 0
                AND (@ExceptId IS NULL OR [SurveyThemeId] <> @ExceptId)",
            new { DepartmentId = departmentId, Name = name, ExceptId = exceptSurveyThemeId },
            cancellationToken).ConfigureAwait(false);
        return found is not null;
    }
}
