using System.Data.Common;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Api.HostedServices;

/// <summary>
/// Validates read and write connections at startup; fails startup before any request is served. Requires database
/// compatibility level 130 or higher (everywhere: OPENJSON and STRING_SPLIT fail below it) and READ_COMMITTED_SNAPSHOT
/// (outside Development and Testing, where it only warns), and warns when every
/// pod's pools together exceed the server's <c>user connections</c> limit (skipped behind a connection pooler).
/// </summary>
public class DatabaseConnectionValidationHostedService(
    IDapperConnectionFactory connectionFactory,
    IOptions<DbConnectionModel> settings,
    IOptions<AppSettingModel> appSettings,
    ILogger<DatabaseConnectionValidationHostedService> logger) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogDebug("Validating database connections...");
        var options = settings.Value;
        bool checkBudget = !options.BehindConnectionPooler;

        try
        {
            // One server for both: the write check counts both pools and covers the database settings.
            bool separateReadServer = !DatabaseConnectionBudget.SameServer(options.Read, options.Write);
            bool separateReadDatabase = separateReadServer
                || !string.Equals(options.Read.DatabaseName, options.Write.DatabaseName, StringComparison.OrdinalIgnoreCase);
            await ValidateConnectionAsync(connectionFactory.CreateReadConnection(), write: false,
                checkBudget && separateReadServer, checkIsolation: separateReadDatabase, cancellationToken).ConfigureAwait(false);
            await ValidateConnectionAsync(connectionFactory.CreateWriteConnection(), write: true,
                checkBudget, checkIsolation: true, cancellationToken).ConfigureAwait(false);

            logger.LogDebug("Database connections validated successfully");
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Database connection validation failed. Application will not start.");
            throw;
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private async Task ValidateConnectionAsync(
        DbConnection connection,
        bool write,
        bool checkBudget,
        bool checkIsolation,
        CancellationToken cancellationToken)
    {
        string connectionType = write ? "write" : "read";
        await using (connection.ConfigureAwait(false))
        {
            await DatabaseConnectionValidator.ValidateAsync(connection, cancellationToken).ConfigureAwait(false);
            logger.LogDebug("Successfully validated {ConnectionType} database connection", connectionType);

            if (checkIsolation)
            {
                await CheckCompatibilityLevelAsync(connection, connectionType, cancellationToken).ConfigureAwait(false);
                await CheckReadCommittedSnapshotAsync(connection, connectionType, cancellationToken).ConfigureAwait(false);
            }

            if (checkBudget)
            {
                await CheckConnectionBudgetAsync(connection, write, connectionType, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Below compatibility level 130 every batch write (OPENJSON) and every integer IN list of 10 or more items
    /// (STRING_SPLIT) fails with error 208, so the service would start and then fail those requests: fail startup in
    /// every environment instead.
    /// </summary>
    private static async Task CheckCompatibilityLevelAsync(DbConnection connection, string connectionType, CancellationToken cancellationToken)
    {
        int level = await DatabaseCompatibility.GetLevelAsync(connection, cancellationToken).ConfigureAwait(false);
        if (level >= DatabaseCompatibility.MinimumLevel)
        {
            return;
        }

        throw new InvalidOperationException(
            $"Database '{connection.Database}' on the {connectionType} server has compatibility level {level}; the data layer " +
            $"needs {DatabaseCompatibility.MinimumLevel} or higher (OPENJSON, STRING_SPLIT). A DBA raises it, after testing the " +
            $"workload: {DatabaseCompatibility.RaiseStatement(connection.Database)}");
    }

    /// <summary>
    /// Without READ_COMMITTED_SNAPSHOT, readers and writers block each other: fine on a developer machine, a source of
    /// queueing and deadlocks under production load. The API never changes it (ALTER DATABASE needs exclusive access).
    /// </summary>
    private async Task CheckReadCommittedSnapshotAsync(DbConnection connection, string connectionType, CancellationToken cancellationToken)
    {
        if (await ReadCommittedSnapshot.IsOnAsync(connection, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        string environment = appSettings.Value.Environment;
        string statement = ReadCommittedSnapshot.EnableStatement(connection.Database);
        if (string.Equals(environment, AppSettingModel.Development, StringComparison.OrdinalIgnoreCase)
            || string.Equals(environment, AppSettingModel.Testing, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "Database {Database} on the {ConnectionType} server has READ_COMMITTED_SNAPSHOT off, so readers and writers " +
                "block each other. Startup fails outside Development and Testing; enable it with: {Statement}",
                connection.Database, connectionType, statement);
            return;
        }

        throw new InvalidOperationException(
            $"Database '{connection.Database}' on the {connectionType} server has READ_COMMITTED_SNAPSHOT off, so readers and " +
            "writers block each other under load. A DBA must enable it once (it rolls back other sessions' open " +
            $"transactions; run it in a quiet window): {statement}");
    }

    /// <summary>
    /// A warning, not a failure: the server's limit is shared with other clients and pods rarely fill their pools,
    /// but a budget over the limit fails under load when new connections are refused. Skipped (Information) when the
    /// login cannot count the server's sessions or the server does not expose its configuration.
    /// </summary>
    private async Task CheckConnectionBudgetAsync(DbConnection connection, bool write, string connectionType, CancellationToken cancellationToken)
    {
        int required = DatabaseConnectionBudget.Required(settings.Value, write);
        int? available;
        try
        {
            available = await DatabaseConnectionBudget.GetAvailableAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch (DbException ex)
        {
            logger.LogInformation(ex, "Database {ConnectionType} server: connection budget check skipped; the server limit could not be read", connectionType);
            return;
        }

        if (available is null)
        {
            logger.LogInformation(
                "Database {ConnectionType} server: connection budget check skipped; counting the server's sessions needs VIEW SERVER STATE",
                connectionType);
            return;
        }

        if (required <= available)
        {
            logger.LogDebug("Database {ConnectionType} server: pools allow {Required} connections of {Available} available", connectionType, required, available);
            return;
        }

        logger.LogWarning(
            "DbConnectionSettings let this service open {Required} connections to the {ConnectionType} server " +
            "({MaxReplicas} pods times their MaxPoolSize), but it accepts {Available} more user connections. Under load, " +
            "new connections will be refused. Lower MaxPoolSize, set MaxReplicas to the real pod count, or raise the " +
            "server's 'user connections' setting.",
            required, connectionType, settings.Value.MaxReplicas ?? DatabaseConnectionBudget.DefaultMaxReplicas, available);
    }
}
