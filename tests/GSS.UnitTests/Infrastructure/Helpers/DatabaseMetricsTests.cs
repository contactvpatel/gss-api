using System.Diagnostics.Metrics;
using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>
/// Database metrics on the GSS.Database meter: SqlClient's counters republished as instruments, plus the open path's
/// pool waits, timeouts and circuit openings, which SqlClient does not count.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class DatabaseMetricsTests
{
    [Fact]
    public void SqlClientCounters_AreRepublished_GaugesAsTheLastValue_SumsAsARunningTotal()
    {
        string unique = $"test-counter-{Guid.NewGuid():N}";
        DatabaseMetrics.Record(unique, "Mean", 4);
        DatabaseMetrics.Record(unique, "Mean", 7);

        DatabaseMetrics.SqlClientGauge(unique).Should().Be(7);
    }

    [Fact]
    public void ConnectionCount_ReportsUsedAndIdleConnections()
    {
        DatabaseMetrics.Record("number-of-active-connections", "Mean", 12);
        DatabaseMetrics.Record("number-of-free-connections", "Mean", 8);

        var measurements = Observe("db.client.connection.count");

        measurements.Should().Contain(("used", 12)).And.Contain(("idle", 8));
    }

    [Fact]
    public void HardConnects_AccumulateTheIncrements()
    {
        long before = Observe("sqlclient.connections.hard_connects").Single().Value;
        DatabaseMetrics.Record("hard-connects", "Sum", 3);
        DatabaseMetrics.Record("hard-connects", "Sum", 2);

        Observe("sqlclient.connections.hard_connects").Single().Value.Should().Be(before + 5);
    }

    [Fact]
    public async Task PoolWaitTimeout_IsCountedAndTimed()
    {
        List<(string Instrument, double Value)> recorded = [];
        using MeterListener listener = Listen(recorded);
        FakeDbConnection connection = new() { OpenException = new InvalidOperationException("Timeout expired... from the pool.") };

        Func<Task> act = () => DatabaseConnections.OpenAsync(connection, new DatabaseOpenCircuit(TimeProvider.System), CancellationToken.None);

        await act.Should().ThrowAsync<DatabaseException>();
        recorded.Should().Contain(m => m.Instrument == "db.client.connection.timeouts" && m.Value == 1);
        recorded.Should().Contain(m => m.Instrument == "db.client.connection.wait_time");
    }

    [Fact]
    public async Task CircuitOpening_AndRejections_AreCounted()
    {
        List<(string Instrument, double Value)> recorded = [];
        using MeterListener listener = Listen(recorded);
        DatabaseOpenCircuit circuit = new(TimeProvider.System, failureThreshold: 1, breakDuration: TimeSpan.FromMinutes(1));

        await Assert.ThrowsAnyAsync<Exception>(() => DatabaseConnections.OpenAsync(
            new FakeDbConnection { OpenException = SqlExceptions.Create(53, severity: 20) }, circuit, CancellationToken.None));
        await Assert.ThrowsAsync<DatabaseException>(() => DatabaseConnections.OpenAsync(new FakeDbConnection(), circuit, CancellationToken.None));

        recorded.Should().Contain(m => m.Instrument == "gss.db.client.connection.circuit_openings");
        recorded.Should().Contain(m => m.Instrument == "gss.db.client.connection.circuit_rejections");
    }

    private static List<(string State, long Value)> Observe(string instrument)
    {
        List<(string, long)> values = [];
        using MeterListener listener = new();
        listener.InstrumentPublished = (i, l) =>
        {
            if (i.Meter.Name == DatabaseMetrics.MeterName && i.Name == instrument)
            {
                l.EnableMeasurementEvents(i);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string state = string.Empty;
            foreach (var tag in tags)
            {
                if (tag.Key == "db.client.connection.state")
                {
                    state = (string)tag.Value!;
                }
            }

            values.Add((state, value));
        });
        listener.Start();
        listener.RecordObservableInstruments();
        return values;
    }

    private static MeterListener Listen(List<(string Instrument, double Value)> recorded)
    {
        MeterListener listener = new();
        listener.InstrumentPublished = (i, l) =>
        {
            if (i.Meter.Name == DatabaseMetrics.MeterName)
            {
                l.EnableMeasurementEvents(i);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, value, _, _) =>
        {
            lock (recorded)
            {
                recorded.Add((i.Name, value));
            }
        });
        listener.SetMeasurementEventCallback<double>((i, value, _, _) =>
        {
            lock (recorded)
            {
                recorded.Add((i.Name, value));
            }
        });
        listener.Start();
        return listener;
    }
}
