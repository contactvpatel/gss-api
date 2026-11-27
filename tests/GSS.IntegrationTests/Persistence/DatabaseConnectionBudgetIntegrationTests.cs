using System.Collections.Concurrent;
using FluentAssertions;
using GSS.Api.HostedServices;
using GSS.Infrastructure.Helpers;
using GSS.IntegrationTests.Fixtures;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// Startup database checks: it warns, without failing, when every pod's pools exceed the server's connection limit,
/// and requires READ_COMMITTED_SNAPSHOT outside Development and Testing.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class DatabaseConnectionBudgetIntegrationTests
{
    [Fact]
    public async Task GetAvailableAsync_ReadsTheServersLimit()
    {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(TestDatabaseSettings.ConnectionString());
        await connection.OpenAsync();

        int? available = await DatabaseConnectionBudget.GetAvailableAsync(connection);

        // The test login (sa) has VIEW SERVER STATE, so the open sessions are counted against the real limit.
        available.Should().BePositive().And.BeLessThan(DatabaseConnectionBudget.EngineMaxConnections);
    }

    [Fact]
    public async Task StartAsync_PoolsOverTheServerLimit_WarnsAndStarts()
    {
        var warnings = await StartAsync(new DbConnectionModel { MaxReplicas = 10000 });

        warnings.Should().ContainSingle().Which.Should().Contain("new connections will be refused").And.Contain("MaxReplicas");
    }

    [Fact]
    public async Task StartAsync_BehindConnectionPooler_SkipsTheCheck()
    {
        var warnings = await StartAsync(new DbConnectionModel { MaxReplicas = 10000, BehindConnectionPooler = true });

        warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_OnePodWithTheDefaultPool_DoesNotWarn()
    {
        var warnings = await StartAsync(new DbConnectionModel());

        warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_ReadCommittedSnapshotOn_StartsInProduction()
    {
        // The test database has it on (TestDatabaseSettings.EnsureDatabase), as production must.
        var warnings = await StartAsync(new DbConnectionModel(), AppSettingModel.Production);

        warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_ReadCommittedSnapshotOff_FailsOutsideDevelopmentAndNamesTheFix()
    {
        await using var database = await ScratchDatabase.CreateAsync();

        Func<Task> act = () => StartAsync(new DbConnectionModel(), AppSettingModel.Production, database.Connection);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"*'{database.Name}'*READ_COMMITTED_SNAPSHOT off*ALTER DATABASE [{database.Name}] SET READ_COMMITTED_SNAPSHOT ON*");
    }

    /// <summary>Below 130, OPENJSON and STRING_SPLIT do not exist: startup fails in every environment, naming the fix.</summary>
    [Theory]
    [InlineData(AppSettingModel.Development)]
    [InlineData(AppSettingModel.Production)]
    public async Task StartAsync_CompatibilityLevelBelow130_FailsEverywhereAndNamesTheFix(string environment)
    {
        await using var database = await ScratchDatabase.CreateAsync(compatibilityLevel: 120);

        Func<Task> act = () => StartAsync(new DbConnectionModel(), environment, database.Connection);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"*'{database.Name}'*compatibility level 120*SET COMPATIBILITY_LEVEL = 130*");
    }

    [Theory]
    [InlineData(AppSettingModel.Development)]
    [InlineData(AppSettingModel.Testing)]
    public async Task StartAsync_ReadCommittedSnapshotOff_OnlyWarnsInDevelopmentAndTesting(string environment)
    {
        await using var database = await ScratchDatabase.CreateAsync();

        var warnings = await StartAsync(new DbConnectionModel(), environment, database.Connection);

        warnings.Should().ContainSingle().Which.Should().Contain("READ_COMMITTED_SNAPSHOT off");
    }

    private static async Task<IReadOnlyCollection<string>> StartAsync(
        DbConnectionModel settings, string environment = AppSettingModel.Testing, ConnectionModel? connection = null)
    {
        settings.Read = connection ?? TestDatabaseSettings.Connection;
        settings.Write = connection ?? TestDatabaseSettings.Connection;
        var appSettings = Options.Create(new AppSettingModel { ApplicationName = "budget-test", Environment = environment });
        DapperConnectionFactory factory = new(Options.Create(settings), appSettings, NullLoggerFactory.Instance);
        WarningLogger logger = new();

        await new DatabaseConnectionValidationHostedService(factory, Options.Create(settings), appSettings, logger).StartAsync(CancellationToken.None);

        return logger.Warnings;
    }

    /// <summary>A new database with SQL Server's defaults (READ_COMMITTED_SNAPSHOT off), dropped afterwards.</summary>
    private sealed class ScratchDatabase : IAsyncDisposable
    {
        private ScratchDatabase(string name)
        {
            Name = name;
            var test = TestDatabaseSettings.Connection;
            Connection = new ConnectionModel
            {
                Host = test.Host,
                Port = test.Port,
                DatabaseName = name,
                UserId = test.UserId,
                Password = test.Password,
                SslMode = test.SslMode,
                // With a minimum, SqlClient opens connections in the background; one arriving after ClearAllPools takes
                // the single-user slot in DisposeAsync, and the drop fails because the database is in use.
                MinPoolSize = 0
            };
        }

        public string Name { get; }

        public ConnectionModel Connection { get; }

        public static async Task<ScratchDatabase> CreateAsync(int? compatibilityLevel = null)
        {
            ScratchDatabase database = new($"gss_rcsi_test_{Guid.NewGuid():N}");
            await database.ExecuteOnMasterAsync($"CREATE DATABASE [{database.Name}]; ALTER DATABASE [{database.Name}] SET READ_COMMITTED_SNAPSHOT OFF;");
            if (compatibilityLevel is { } level)
            {
                await database.ExecuteOnMasterAsync($"ALTER DATABASE [{database.Name}] SET COMPATIBILITY_LEVEL = {level};");
            }

            return database;
        }

        public async ValueTask DisposeAsync()
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            await ExecuteOnMasterAsync($"ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}];");
        }

        private async Task ExecuteOnMasterAsync(string sql)
        {
            var master = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(TestDatabaseSettings.ConnectionString()) { InitialCatalog = "master" };
            await using var connection = new Microsoft.Data.SqlClient.SqlConnection(master.ConnectionString);
            await connection.OpenAsync();
            await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class WarningLogger : ILogger<DatabaseConnectionValidationHostedService>
    {
        public ConcurrentQueue<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Enqueue(formatter(state, exception));
            }
        }
    }
}
