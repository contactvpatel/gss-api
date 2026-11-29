using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.DesignAsset</c>. Reads leave out the bytes, which only the image download needs, so checking
/// which images a design may reference never loads them.
/// </summary>
public sealed class DesignAssetRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<DesignAsset>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        IDesignAssetRepository
{
    /// <summary>Every read starts here: the table's columns but the bytes, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [DesignAssetId], [DepartmentId], [ContentType], [Sha256], [ByteLength], [Width], [Height],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[DesignAsset]";

    protected override string TableName => "DesignAsset";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    /// <remarks>The bytes are written once, by the single insert, and never changed.</remarks>
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("DepartmentId", e => e.DepartmentId),
        Column("ContentType", e => e.ContentType, "NVARCHAR(50)"),
        Column("Sha256", e => e.Sha256, "NVARCHAR(64)"),
        Column("ByteLength", e => e.ByteLength),
        Column("Width", e => e.Width),
        Column("Height", e => e.Height)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[DesignAsset]
                ([DepartmentId], [ContentType], [Sha256], [ByteLength], [Width], [Height], [Content],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@DepartmentId, @ContentType, @Sha256, @ByteLength, @Width, @Height, @Content,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[DesignAsset]
            SET [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [DesignAssetId] = @DesignAssetId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<DesignAsset?> GetByHashAsync(int departmentId, string sha256, CancellationToken cancellationToken = default)
    {
        return QueryFirstOrDefaultAsync<DesignAsset>(
            Select + " WHERE [DepartmentId] = @DepartmentId AND [Sha256] = @Sha256 AND [IsDeleted] = 0",
            new { DepartmentId = departmentId, Sha256 = sha256 },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<DesignAsset?> GetWithContentAsync(int designAssetId, CancellationToken cancellationToken = default)
    {
        return QueryFirstOrDefaultAsync<DesignAsset>(
            @"SELECT [DesignAssetId], [DepartmentId], [ContentType], [Sha256], [ByteLength], [Width], [Height], [Content],
                     [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
              FROM [dbo].[DesignAsset]
              WHERE [DesignAssetId] = @DesignAssetId AND [IsDeleted] = 0",
            new { DesignAssetId = designAssetId },
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<int>> FindInDepartmentAsync(
        IReadOnlyList<int> designAssetIds, int departmentId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(designAssetIds);
        if (designAssetIds.Count == 0)
        {
            return [];
        }

        return await QueryAsync<int>(
            @"SELECT [DesignAssetId] FROM [dbo].[DesignAsset]
              WHERE [DesignAssetId] IN @Ids AND [DepartmentId] = @DepartmentId AND [IsDeleted] = 0",
            new { Ids = designAssetIds.ToArray(), DepartmentId = departmentId },
            cancellationToken).ConfigureAwait(false);
    }
}
