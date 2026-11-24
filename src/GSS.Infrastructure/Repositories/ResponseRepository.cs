using Dapper;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.Response</c> (legacy table; <c>LanguageMetadata</c> holds the translations as JSON).
/// </summary>
public sealed class ResponseRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<Response>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext), IResponseRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [ResponseId], [Name], [DepartmentId], [LanguageMetadata],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[Response]";

    protected override string TableName => "Response";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "NVARCHAR(512)"),
        Column("DepartmentId", e => e.DepartmentId),
        Column("LanguageMetadata", e => e.LanguageMetadata, "NVARCHAR(MAX)")
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[Response]
                ([Name], [DepartmentId], [LanguageMetadata], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @DepartmentId, @LanguageMetadata, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[Response]
            SET [Name] = @Name, [DepartmentId] = @DepartmentId, [LanguageMetadata] = @LanguageMetadata,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [ResponseId] = @ResponseId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<Response?> FindByNameAsync(string name, int departmentId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        return QueryFirstOrDefaultAsync<Response>(
            Select + " WHERE [DepartmentId] = @DepartmentId AND [Name] = @Name AND [IsDeleted] = 0 ORDER BY [ResponseId]",
            new { DepartmentId = departmentId, Name = name },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Response>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<Response>(
            Select + " WHERE [IsDeleted] = 0 AND [DepartmentId] IN @DepartmentIds ORDER BY [ResponseId]",
            new { DepartmentIds = departmentIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Response]
                WHERE [DepartmentId] = @DepartmentId AND [Name] = @Name AND [IsDeleted] = 0 AND [ResponseId] <> @ExcludeId
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql,
            new { DepartmentId = departmentId, Name = name, ExcludeId = excludeId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindIdsWithActiveQuestionsAsync(IReadOnlyList<int> responseIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(responseIds);
        if (responseIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            @"SELECT DISTINCT qr.[ResponseId]
              FROM [dbo].[QuestionResponse] qr
              INNER JOIN [dbo].[Question] q ON q.[QuestionId] = qr.[QuestionId] AND q.[IsDeleted] = 0
              WHERE qr.[ResponseId] IN @Ids AND qr.[IsDeleted] = 0",
            new { Ids = responseIds },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> IsInDepartmentsAsync(int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        if (departmentIds.Count == 0)
        {
            return false;
        }

        const string sql = @"
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM [dbo].[Response]
                WHERE [ResponseId] = @ResponseId AND [DepartmentId] IN @DepartmentIds AND [IsDeleted] = 0
            ) THEN 1 ELSE 0 END AS BIT)";

        return await QueryFirstOrDefaultAsync<bool>(
            sql, new { ResponseId = responseId, DepartmentIds = departmentIds }, cancellationToken).ConfigureAwait(false);
    }
}
