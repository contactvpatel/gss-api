using System.Data;
using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>
/// Request-path opens: SqlClient's pool-exhausted open (a plain InvalidOperationException) becomes a classified
/// timeout, so the client gets 503, not 500.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class DatabaseConnectionsTests
{
    [Fact]
    public async Task OpenAsync_PoolExhausted_IsADatabaseTimeoutKeepingTheOriginal()
    {
        InvalidOperationException poolTimeout = new("Timeout expired. The timeout period elapsed prior to obtaining a connection from the pool.");
        FakeDbConnection connection = new() { OpenException = poolTimeout };

        Func<Task> act = () => DatabaseConnections.OpenAsync(connection, CancellationToken.None);

        var thrown = (await act.Should().ThrowAsync<DatabaseException>()).Which;
        thrown.Failure.Should().Be(DatabaseFailure.Timeout);
        thrown.InnerException.Should().BeSameAs(poolTimeout);
        new SqlServerErrorClassifier().Classify(thrown).Should().Be(DatabaseFailure.Timeout);
    }

    [Fact]
    public async Task OpenAsync_DisposedConnection_IsABugAndPropagatesUnchanged()
    {
        FakeDbConnection connection = new() { OpenException = new ObjectDisposedException("SqlConnection") };

        Func<Task> act = () => DatabaseConnections.OpenAsync(connection, CancellationToken.None);

        await act.Should().ThrowExactlyAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task OpenAsync_ServerError_StaysASqlExceptionForTheClassifier()
    {
        FakeDbConnection connection = new() { OpenException = SqlExceptions.Create(18456, severity: 14) };

        Func<Task> act = () => DatabaseConnections.OpenAsync(connection, CancellationToken.None);

        await act.Should().ThrowAsync<SqlException>();
    }

    [Fact]
    public async Task OpenAsync_Cancelled_PropagatesTheCancellation()
    {
        FakeDbConnection connection = new() { OpenException = new OperationCanceledException() };

        Func<Task> act = () => DatabaseConnections.OpenAsync(connection, CancellationToken.None);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task OpenAsync_OpenConnection_IsLeftAsItIs()
    {
        FakeDbConnection connection = new();
        await connection.OpenAsync();

        await DatabaseConnections.OpenAsync(connection, CancellationToken.None);

        connection.OpenCount.Should().Be(1);
        connection.State.Should().Be(ConnectionState.Open);
    }
}
