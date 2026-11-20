using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Helpers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Real SQL Server errors reach the classifier with the numbers it maps (SqlClient never sets SqlState).</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SqlServerErrorsIntegrationTests
{
    private readonly SqlServerErrorClassifier _classifier = new();

    [Fact]
    public async Task DuplicateKey_IsAUniqueViolation()
    {
        var exception = await CaptureAsync("""
            CREATE TABLE #dup ([id] INT PRIMARY KEY);
            INSERT INTO #dup VALUES (1);
            INSERT INTO #dup VALUES (1);
            """);

        exception.SqlState.Should().BeNull();
        _classifier.Classify(exception).Should().Be(DatabaseFailure.UniqueViolation);
    }

    [Fact]
    public async Task CommandTimeout_IsATimeout()
    {
        var exception = await CaptureAsync("WAITFOR DELAY '00:00:05'", commandTimeoutSeconds: 1);

        _classifier.Classify(exception).Should().Be(DatabaseFailure.Timeout);
    }

    [Fact]
    public async Task InvalidSql_IsNotClassified()
    {
        // A bug, not an outage: the handler answers 500, never 503.
        var exception = await CaptureAsync("SELECT * FROM [dbo].[no_such_table]");

        _classifier.Classify(exception).Should().BeNull();
    }

    [Fact]
    public async Task MissingDatabase_IsReportedByNameAndServer()
    {
        var builder = new SqlConnectionStringBuilder(TestDatabaseSettings.ConnectionString()) { InitialCatalog = $"gss_missing_test_{Guid.NewGuid():N}" };
        await using SqlConnection connection = new(builder.ConnectionString);

        Func<Task> act = () => DatabaseConnectionValidator.OpenAsync(connection);

        (await act.Should().ThrowAsync<InvalidOperationException>().WithMessage($"Database '{builder.InitialCatalog}' does not exist*"))
            .Which.InnerException.Should().BeOfType<SqlException>().Which.Number.Should().Be(SqlServerErrors.CannotOpenDatabase);
    }

    private static async Task<SqlException> CaptureAsync(string sql, int commandTimeoutSeconds = 30)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());
        await connection.OpenAsync();
        await using SqlCommand command = new(sql, connection) { CommandTimeout = commandTimeoutSeconds };

        Func<Task> act = () => command.ExecuteNonQueryAsync();

        return (await act.Should().ThrowAsync<SqlException>()).Which;
    }
}
