using Dapper;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.Response</c> (legacy table with an unused <c>LanguageMetadata</c> column).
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
        SELECT [ResponseId], [Name], [DepartmentId],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[Response]";

    protected override string TableName => "Response";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Name", e => e.Name, "NVARCHAR(512)"),
        Column("DepartmentId", e => e.DepartmentId)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[Response]
                ([Name], [DepartmentId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@Name, @DepartmentId, @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[Response]
            SET [Name] = @Name, [DepartmentId] = @DepartmentId,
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
}
