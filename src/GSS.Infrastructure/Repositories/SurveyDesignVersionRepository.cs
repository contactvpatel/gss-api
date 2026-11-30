using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Repositories.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// Dapper access to <c>dbo.SurveyDesignVersion</c>.
/// </summary>
public sealed class SurveyDesignVersionRepository(
    IDapperConnectionFactory connectionFactory,
    IDapperTransactionManager transactionManager,
    ILoggerFactory loggerFactory,
    TimeProvider timeProvider,
    IUserContext userContext)
    : DapperRepositoryBase<SurveyDesignVersion>(connectionFactory, transactionManager, loggerFactory, timeProvider, userContext),
        ISurveyDesignVersionRepository
{
    /// <summary>Every read starts here: the table's columns, named like the entity's properties.</summary>
    private const string Select = @"
        SELECT [SurveyDesignVersionId], [SurveyId], [SurveyThemeId], [OverridesJson], [ThankYouJson],
               [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy]
        FROM [dbo].[SurveyDesignVersion]";

    protected override string TableName => "SurveyDesignVersion";

    protected override string SelectSql => Select;

    /// <inheritdoc />
    protected override IReadOnlyList<BatchColumn> BatchColumns =>
    [
        Column("SurveyId", e => e.SurveyId),
        Column("SurveyThemeId", e => e.SurveyThemeId),
        Column("OverridesJson", e => e.OverridesJson),
        Column("ThankYouJson", e => e.ThankYouJson)
    ];

    protected override string BuildInsertSql()
    {
        return @"
            INSERT INTO [dbo].[SurveyDesignVersion]
                ([SurveyId], [SurveyThemeId], [OverridesJson], [ThankYouJson],
                 [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES
                (@SurveyId, @SurveyThemeId, @OverridesJson, @ThankYouJson,
                 @IsDeleted, @Created, @CreatedBy, @LastUpdated, @LastUpdatedBy);
            SELECT CAST(SCOPE_IDENTITY() AS int)";
    }

    // Versions are only added; the base still needs an update statement.
    protected override string BuildUpdateSql()
    {
        return @"
            UPDATE [dbo].[SurveyDesignVersion]
            SET [SurveyId] = @SurveyId, [SurveyThemeId] = @SurveyThemeId, [OverridesJson] = @OverridesJson,
                [ThankYouJson] = @ThankYouJson,
                [LastUpdated] = @LastUpdated, [LastUpdatedBy] = @LastUpdatedBy
            WHERE [SurveyDesignVersionId] = @SurveyDesignVersionId AND [IsDeleted] = 0";
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SurveyDesignVersion>> GetLatestAsync(
        int surveyId, int limit, CancellationToken cancellationToken = default)
    {
        return QueryAsync<SurveyDesignVersion>(
            Select + @" WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0
                ORDER BY [SurveyDesignVersionId] DESC OFFSET 0 ROWS FETCH NEXT @Limit ROWS ONLY",
            new { SurveyId = surveyId, Limit = limit },
            cancellationToken);
    }
}
