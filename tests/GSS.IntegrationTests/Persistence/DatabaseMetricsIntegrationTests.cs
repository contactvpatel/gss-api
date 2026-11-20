using System.Diagnostics.Tracing;
using FluentAssertions;
using GSS.Infrastructure.Helpers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>SqlClient's pool counters reach the GSS.Database meter from a real server, without switching on its trace.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class DatabaseMetricsIntegrationTests
{
    [Fact]
    public async Task OpenConnections_AreReportedBySqlClientsCounters()
    {
        DatabaseMetrics.EnsureStarted();
        List<SqlConnection> held = [];
        try
        {
            for (int i = 0; i < 3; i++)
            {
                SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-metrics-test"));
                await DatabaseConnections.OpenAsync(connection, CancellationToken.None);
                held.Add(connection);
            }

            // SqlClient reports every CounterIntervalSeconds.
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(4 * DatabaseMetrics.CounterIntervalSeconds));
            while (DatabaseMetrics.SqlClientGauge("number-of-active-connections") < 3)
            {
                await Task.Delay(250, timeout.Token);
            }

            DatabaseMetrics.SqlClientGauge("number-of-pooled-connections").Should().BeGreaterThanOrEqualTo(3);
        }
        finally
        {
            foreach (var connection in held)
            {
                await connection.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Listening_DoesNotEnableSqlClientsTraceEvents()
    {
        DatabaseMetrics.EnsureStarted();
        SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-metrics-test"));
        await using (connection)
        {
            await DatabaseConnections.OpenAsync(connection, CancellationToken.None);
        }

        // Informational with every keyword is SqlClient's trace (about 137 events and 60 KB per query): it must stay off,
        // while the source itself is enabled for its counters.
        var source = EventSource.GetSources().Single(s => s.Name == DatabaseMetrics.SqlClientEventSourceName);
        source.IsEnabled().Should().BeTrue();
        source.IsEnabled(EventLevel.Informational, EventKeywords.All).Should().BeFalse();
    }
}
