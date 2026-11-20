using FluentAssertions;
using GSS.Infrastructure.DbUp.Core;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// The migration lock on a real SQL Server: during a rolling deploy one instance migrates and the others wait for it.
/// Each test uses its own resource, so it never blocks the app's real migrations.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class MigrationLockIntegrationTests
{
    private static readonly string ConnectionString = MigrationLock.ConnectionString(TestDatabaseSettings.ConnectionString("gss-lock-test"));

    [Fact]
    public async Task Acquire_HeldByAnotherInstance_WaitsUntilItIsReleased()
    {
        string resource = NewResource();
        await using SqlConnection holder = await OpenAsync();
        MigrationLock.Acquire(holder, resource, TimeSpan.FromSeconds(1), NullLogger.Instance);

        await using SqlConnection waiter = await OpenAsync();
        Task waiting = Task.Run(() => MigrationLock.Acquire(waiter, resource, TimeSpan.FromSeconds(30), NullLogger.Instance));
        await Task.Delay(TimeSpan.FromSeconds(1));
        waiting.IsCompleted.Should().BeFalse("the second instance waits while the first migrates");

        MigrationLock.Release(holder, resource, NullLogger.Instance);

        await waiting.WaitAsync(TimeSpan.FromSeconds(15));
        (await LockModeAsync(waiter, resource)).Should().Be("Exclusive");
    }

    [Fact]
    public async Task Acquire_HeldForTheWholeTimeout_FailsStartup()
    {
        string resource = NewResource();
        await using SqlConnection holder = await OpenAsync();
        MigrationLock.Acquire(holder, resource, TimeSpan.FromSeconds(1), NullLogger.Instance);

        await using SqlConnection waiter = await OpenAsync();
        Action act = () => MigrationLock.Acquire(waiter, resource, TimeSpan.FromSeconds(1), NullLogger.Instance);

        act.Should().Throw<TimeoutException>().WithMessage($"*'{resource}'*AdvisoryLockTimeoutSeconds*");
    }

    [Fact]
    public async Task ClosingTheHoldersConnection_ReleasesTheLock()
    {
        // A crashed instance never calls Release: its unpooled session ends, and the lock with it.
        string resource = NewResource();
        SqlConnection holder = await OpenAsync();
        MigrationLock.Acquire(holder, resource, TimeSpan.FromSeconds(1), NullLogger.Instance);
        await holder.DisposeAsync();

        await using SqlConnection next = await OpenAsync();
        MigrationLock.Acquire(next, resource, TimeSpan.FromSeconds(1), NullLogger.Instance);

        (await LockModeAsync(next, resource)).Should().Be("Exclusive");
    }

    [Fact]
    public async Task Release_WithoutTheLock_DoesNotThrow()
    {
        await using SqlConnection connection = await OpenAsync();

        Action act = () => MigrationLock.Release(connection, NewResource(), NullLogger.Instance);

        act.Should().NotThrow();
    }

    [Fact]
    public void ConnectionString_IsUnpooled()
    {
        new SqlConnectionStringBuilder(ConnectionString).Pooling.Should().BeFalse("closing the connection must end the session that owns the lock");
    }

    private static string NewResource()
    {
        return "gss-lock-test:" + Guid.NewGuid().ToString("N");
    }

    private static async Task<SqlConnection> OpenAsync()
    {
        SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<string> LockModeAsync(SqlConnection connection, string resource)
    {
        await using SqlCommand command = new("SELECT APPLOCK_MODE('public', @Resource, 'Session')", connection);
        command.Parameters.AddWithValue("@Resource", resource);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
