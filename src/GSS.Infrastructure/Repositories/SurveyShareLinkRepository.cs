using Dapper;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyShareLink</c>. The token columns are written once by the single insert (they are not
/// batch columns, like <c>DesignAsset.Content</c>); an update changes only the manager-editable columns.
/// </summary>
public sealed class SurveyShareLinkRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyShareLink>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyShareLinkRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyShareLinkId], [SurveyId], [ApplicationId], [TokenHash], [TokenCipher], [TokenKeyVersion],
               [AccessMode], [Label], [OpensAt], [ClosesAt], [MaxResponses], [IsActive],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyShareLink]";

    protected override string TableName => "SurveyShareLink";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("Label", e => e.Label, "NVARCHAR(100)"),
        Column("OpensAt", e => e.OpensAt),
        Column("ClosesAt", e => e.ClosesAt),
        Column("MaxResponses", e => e.MaxResponses),
        Column("IsActive", e => e.IsActive)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyShareLink]
                ([SurveyId], [ApplicationId], [TokenHash], [TokenCipher], [TokenKeyVersion], [AccessMode], [Label],
                 [OpensAt], [ClosesAt], [MaxResponses], [IsActive],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @ApplicationId, @TokenHash, @TokenCipher, @TokenKeyVersion, @AccessMode, @Label,
                 @OpensAt, @ClosesAt, @MaxResponses, @IsActive,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyShareLink]
            SET [Label] = @Label, [OpensAt] = @OpensAt, [ClosesAt] = @ClosesAt, [MaxResponses] = @MaxResponses,
                [IsActive] = @IsActive, [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyShareLinkId] = @SurveyShareLinkId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public async Task<bool> UpdateTokenCipherAsync(
        int id, byte[] cipher, byte keyVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cipher);
        // Only the audit values are taken from this stub; it is never written as a whole.
        var audit = new SurveyShareLink { SurveyShareLinkId = id };
        SetAuditFieldsForUpdate(audit);

        int rows = await WriteAsync((connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE [dbo].[SurveyShareLink]
              SET [TokenCipher] = @Cipher, [TokenKeyVersion] = @KeyVersion,
                  [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
              WHERE [SurveyShareLinkId] = @Id AND [IsDeleted] = 0",
            new { Id = id, Cipher = cipher, KeyVersion = keyVersion, audit.LastUpdated, audit.LastUpdatedBy },
            transaction,
            cancellationToken: cancellationToken)), cancellationToken).ConfigureAwait(false);
        return rows > 0;
    }

    /// <inheritdoc />
    public Task<SurveyShareLink?> GetByTokenHashAsync(byte[] hash, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hash);
        return QueryFirstOrDefaultAsync<SurveyShareLink>(
            Select + " WHERE [TokenHash] = @Hash AND [IsDeleted] = 0",
            new { Hash = hash },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<SurveyShareLink?> GetByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        return QueryFirstOrDefaultAsync<SurveyShareLink>(
            Select + " WHERE [ApplicationId] = @ApplicationId AND [IsDeleted] = 0",
            new { ApplicationId = applicationId },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyShareLink>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyShareLink>(
            Select + " WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0 ORDER BY [SurveyShareLinkId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<Guid>> GetSsoApplicationIdsAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        // Deleted links too, on purpose: their responses stay, so the person's response must still be found.
        return QueryAsync<Guid>(
            @"SELECT [ApplicationId] FROM [dbo].[SurveyShareLink]
              WHERE [SurveyId] = @SurveyId AND [AccessMode] = N'Sso'
              ORDER BY [SurveyShareLinkId]",
            new { SurveyId = surveyId },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyShareLink>> GetNeedingRotationAsync(
        byte currentVersion, int take, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyShareLink>(
            Select + @" WHERE [TokenKeyVersion] <> @CurrentVersion AND [IsDeleted] = 0
                ORDER BY [SurveyShareLinkId] OFFSET 0 ROWS FETCH NEXT @Take ROWS ONLY",
            new { CurrentVersion = currentVersion, Take = take },
            cancellationToken);
    }
}
