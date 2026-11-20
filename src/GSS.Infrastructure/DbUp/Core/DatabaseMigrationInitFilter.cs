using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using DbUp;
using DbUp.Builder;
using DbUp.Engine;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.DbUp.Core;

/// <summary>
/// Runs DbUp migrations and environment seeds under the distributed migration lock (<see cref="MigrationLock"/>)
/// before the pipeline is built: during a rolling deploy one instance migrates and the others wait for it. Failures
/// throw, so the host does not start. The database must already exist.
/// </summary>
public class DatabaseMigrationInitFilter(
    IOptionsMonitor<AppSettingModel> appSettingModel,
    IOptionsMonitor<DatabaseMigrationOptions> databaseMigrationOptions,
    IOptions<DbConnectionModel> connectionSettings,
    ILogger<DatabaseMigrationInitFilter> logger) : IStartupFilter
{
    private static readonly string BaseNamespace = typeof(DatabaseMigrationInitFilter).Namespace!
        .Replace(".Core", ""); // GSS.Infrastructure.DbUp

    private static readonly string MigrationsNamespace = $"{BaseNamespace}.Migrations";
    private static readonly string SeedsNamespacePrefix = $"{BaseNamespace}.Seeds.";
    private static readonly TimeSpan ScriptTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Pause between attempts at a script that hit the statement lock timeout.</summary>
    private static readonly TimeSpan LockTimeoutRetryDelay = TimeSpan.FromSeconds(3);

    /// <summary>Appended to the application name of migration connections.</summary>
    public const string MigrationApplicationNameSuffix = "-migrations";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        if (!databaseMigrationOptions.CurrentValue.Enabled)
        {
            logger.LogInformation("Database migration is disabled; skipping migration and seed.");
            return next;
        }

        return app =>
        {
            RunMigrationsAndSeeds();
            next(app);
        };
    }

    private void RunMigrationsAndSeeds()
    {
        var options = databaseMigrationOptions.CurrentValue;

        // The validated Write connection (settings are never missing here: ValidateOnStart), made for migrations only
        // and named so a DBA sees which sessions are migrating.
        string dbConnectionString = new SqlConnectionStringBuilder(
            DatabaseConnectionStrings.Create(connectionSettings.Value.Write, appSettingModel.CurrentValue.ApplicationName + MigrationApplicationNameSuffix))
        {
            // Pooled migration connections would outlive startup in a pool nothing uses again.
            Pooling = false
        }.ConnectionString;
        string lockResource = string.IsNullOrWhiteSpace(options.MigrationLockResource)
            ? MigrationJournal.LockResource
            : options.MigrationLockResource;

        DbUpLoggerExtension dbUpLogger = new(logger);

        using SqlConnection lockConnection = new(MigrationLock.ConnectionString(dbConnectionString));
        DatabaseConnectionValidator.Open(lockConnection); // missing database → detailed error, never created
        MigrationLock.Acquire(lockConnection, lockResource, TimeSpan.FromSeconds(options.AdvisoryLockTimeoutSeconds), logger);
        try
        {
            RunMigrations(dbConnectionString, dbUpLogger, options);
            RunSeeds(dbConnectionString, dbUpLogger, options);
        }
        finally
        {
            MigrationLock.Release(lockConnection, lockResource, logger);
        }
    }

    /// <summary>
    /// Pending migrations in order, each in its own transaction (so an enum value added by one script is committed
    /// before the next uses it), except <c>-NoTransaction</c> scripts (<see cref="MigrationBatches"/>).
    /// </summary>
    private void RunMigrations(string connectionString, DbUpLoggerExtension dbUpLogger, DatabaseMigrationOptions options)
    {
        var pending = BuildUpgrader(connectionString, MigrationsNamespace, dbUpLogger, options.LockTimeoutSeconds).GetScriptsToExecute();
        if (pending.Count == 0)
        {
            logger.LogInformation("No pending migrations detected; skipping migration.");
            return;
        }

        logger.LogInformation("{Count} pending migrations found; starting migration.", pending.Count);
        foreach ((bool transactional, var scripts) in MigrationBatches.Plan(pending.Select(s => s.Name)))
        {
            HashSet<string> batch = [.. scripts];
            PerformUpgrade(
                () => BuildUpgrader(connectionString, MigrationsNamespace, dbUpLogger, options.LockTimeoutSeconds, transactional, batch.Contains),
                script => $"Database migration failed in script '{script}'.",
                options.LockTimeoutAttempts);
        }

        logger.LogInformation("Database migrations completed successfully.");
    }

    /// <summary>
    /// Runs the upgrade; throws if it fails. A script that hit the statement lock timeout (error 1222) rolled back and
    /// runs again, up to <paramref name="attempts"/> times; scripts that succeeded are journaled and not repeated.
    /// </summary>
    private void PerformUpgrade(Func<UpgradeEngine> buildUpgrader, Func<string?, string> failureMessage, int attempts)
    {
        for (int attempt = 1; ; attempt++)
        {
            var result = buildUpgrader().PerformUpgrade();
            if (result.Successful)
            {
                return;
            }

            if (attempt >= attempts || !IsLockTimeout(result.Error))
            {
                throw new InvalidOperationException(failureMessage(result.ErrorScript?.Name), result.Error);
            }

            logger.LogWarning(
                "Script {Script} timed out waiting for a lock (attempt {Attempt} of {Attempts}); retrying in {DelaySeconds} s.",
                result.ErrorScript?.Name, attempt, attempts, LockTimeoutRetryDelay.TotalSeconds);
            Thread.Sleep(LockTimeoutRetryDelay);
        }
    }

    private static bool IsLockTimeout(Exception? exception)
    {
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is SqlException { Number: SqlServerErrors.LockTimeout })
            {
                return true;
            }
        }

        return false;
    }

    private static UpgradeEngine BuildUpgrader(
        string connectionString,
        string scriptNamespace,
        DbUpLoggerExtension dbUpLogger,
        int lockTimeoutSeconds,
        bool transactional = true,
        Func<string, bool>? includeScript = null)
    {
        var assembly = typeof(DatabaseMigrationInitFilter).Assembly;
        string prefix = scriptNamespace.EndsWith('.') ? scriptNamespace : scriptNamespace + ".";
        var builder = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScripts(new PrefixStrippingScriptProvider(
                assembly,
                scriptNamespace,
                s => s.StartsWith(prefix, StringComparison.Ordinal) && (includeScript is null || includeScript(s[prefix.Length..]))))
            .WithVariablesDisabled()
            .WithPreprocessor(new LockTimeoutPreprocessor(lockTimeoutSeconds))
            .WithExecutionTimeout(ScriptTimeout)
            .JournalToSqlTable(MigrationJournal.Schema, MigrationJournal.Table)
            .LogTo(dbUpLogger);

        return (transactional ? builder.WithTransactionPerScript() : builder.WithoutTransaction()).Build();
    }


    private void RunSeeds(string connectionString, DbUpLoggerExtension dbUpLogger, DatabaseMigrationOptions options)
    {
        string environmentName = appSettingModel.CurrentValue.Environment;
        if (string.IsNullOrWhiteSpace(environmentName))
        {
            logger.LogInformation("AppSettings:Environment not set; skipping seed scripts.");
            return;
        }

        string seedsNamespace = SeedsNamespacePrefix + environmentName + ".";
        logger.LogInformation("Running seed scripts for environment {Environment}.", environmentName);

        if (!BuildUpgrader(connectionString, seedsNamespace, dbUpLogger, options.LockTimeoutSeconds).IsUpgradeRequired())
        {
            logger.LogInformation("No new seed data scripts found; skipping seeding for {Environment}.", environmentName);
            return;
        }

        PerformUpgrade(
            () => BuildUpgrader(connectionString, seedsNamespace, dbUpLogger, options.LockTimeoutSeconds),
            script => $"Seed scripts for {environmentName} failed in script '{script}'.",
            options.LockTimeoutAttempts);

        logger.LogInformation("Seed scripts for {Environment} completed successfully.", environmentName);
    }
}
