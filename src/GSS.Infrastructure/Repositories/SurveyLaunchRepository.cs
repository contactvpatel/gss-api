using Dapper;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;

namespace GSS.Infrastructure.Repositories;

/// <summary>
/// <see cref="ISurveyLaunchRepository"/> over Dapper.
/// </summary>
public sealed class SurveyLaunchRepository : ISurveyLaunchRepository
{
    private const string Columns = @"[SurveyLaunchId], [LaunchKey], [Source], [SurveyId], [ApplicationId], [UserId], [RoleId],
       [PositionId], [EventId], [EntityId], [GeoLevelId], [DepartmentId], [SurveyOccurrenceId], [PersonId],
       [PersonEntityId], [Mode], [HostTheme], [PrefillJson], [Created], [ExpiresAt], [ConsumedAt]";

    private const string InsertSql = @"INSERT INTO [dbo].[SurveyLaunch]
    ([LaunchKey], [Source], [SurveyId], [ApplicationId], [UserId], [RoleId], [PositionId], [EventId], [EntityId],
     [GeoLevelId], [DepartmentId], [SurveyOccurrenceId], [PersonId], [PersonEntityId], [Mode], [HostTheme],
     [PrefillJson], [Created], [ExpiresAt])
OUTPUT INSERTED.[SurveyLaunchId]
VALUES
    (@LaunchKey, @Source, @SurveyId, @ApplicationId, @UserId, @RoleId, @PositionId, @EventId, @EntityId,
     @GeoLevelId, @DepartmentId, @SurveyOccurrenceId, @PersonId, @PersonEntityId, @Mode, @HostTheme,
     @PrefillJson, @Created, @ExpiresAt);";

    private const string GetActiveSql = "SELECT " + Columns + @"
FROM [dbo].[SurveyLaunch]
WHERE [LaunchKey] = @LaunchKey AND [ExpiresAt] > @Now";

    private const string ConsumeSql = @"UPDATE [dbo].[SurveyLaunch] SET [ConsumedAt] = @Now
WHERE [LaunchKey] = @LaunchKey AND [ConsumedAt] IS NULL AND [ExpiresAt] > @Now AND [Source] = @Source";

    /// <summary>The launch source column's width (<c>nvarchar(20)</c>), so the parameter matches it.</summary>
    private const int SourceLength = 20;

    private const string DeleteExpiredSql = @"DELETE TOP (@BatchSize) FROM [dbo].[SurveyLaunch]
WHERE [ExpiresAt] < @Before";

    private readonly IDapperConnectionFactory _connectionFactory;
    private readonly IDapperTransactionManager _transactionManager;

    /// <summary>Joins the Unit of Work's transaction when one is open.</summary>
    public SurveyLaunchRepository(IDapperConnectionFactory connectionFactory, IDapperTransactionManager transactionManager)
    {
        DapperSettings.EnsureConfigured();
        _connectionFactory = connectionFactory;
        _transactionManager = transactionManager;
    }

    /// <inheritdoc />
    public async Task<SurveyLaunchRecord> AddAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(launch);
        launch.SurveyLaunchId = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QuerySingleAsync<int>(
                new CommandDefinition(InsertSql, launch, transaction, cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return launch;
    }

    /// <inheritdoc />
    public Task<SurveyLaunchRecord?> GetActiveAsync(Guid launchKey, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        return DapperCalls.ReadAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.QueryFirstOrDefaultAsync<SurveyLaunchRecord>(
                new CommandDefinition(GetActiveSql, new { LaunchKey = launchKey, Now = nowUtc }, transaction, cancellationToken: cancellationToken)),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> TryConsumeAsync(Guid launchKey, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        int rows = await DapperCalls.WriteAsync(_connectionFactory, _transactionManager,
            (connection, transaction) => connection.ExecuteAsync(new CommandDefinition(
                ConsumeSql,
                new
                {
                    LaunchKey = launchKey,
                    Now = nowUtc,
                    Source = new DbString { Value = SurveyLaunchSources.PublicLink, IsAnsi = false, Length = SourceLength }
                },
                transaction,
                cancellationToken: cancellationToken)),
            cancellationToken).ConfigureAwait(false);
        return rows == 1;
    }

    /// <inheritdoc />
    public async Task<int> DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        // A background job: its own connection, never a request's transaction.
        var connection = _connectionFactory.CreateWriteConnection();
        await using (connection.ConfigureAwait(false))
        {
            await DatabaseConnections.OpenAsync(connection, cancellationToken).ConfigureAwait(false);
            return await connection.ExecuteAsync(new CommandDefinition(
                DeleteExpiredSql, new { Before = beforeUtc, BatchSize = batchSize }, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }
    }
}
