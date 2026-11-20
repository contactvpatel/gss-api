using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>
/// Fail-fast for opens during an outage: after repeated unreachable-server failures, opens fail at once instead of each
/// request waiting the connect timeout; pool waits (overload) never count.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class DatabaseOpenCircuitTests
{
    private readonly SteppingClock _clock = new();

    [Fact]
    public async Task UnreachableServer_OpensTheCircuitAfterTheThreshold_ThenFailsFastWithoutOpening()
    {
        DatabaseOpenCircuit circuit = new(_clock, failureThreshold: 3);
        for (int i = 0; i < 3; i++)
        {
            await FailToOpenAsync(circuit, SqlExceptions.Create(53, severity: 20));
        }

        FakeDbConnection next = new();
        Func<Task> act = () => DatabaseConnections.OpenAsync(next, circuit, CancellationToken.None);

        (await act.Should().ThrowAsync<DatabaseException>()).Which.Failure.Should().Be(DatabaseFailure.Unavailable);
        next.OpenCount.Should().Be(0, "an open circuit does not even try");
    }

    [Fact]
    public async Task AfterTheBreak_OpensAreTriedAgain_AndASuccessClosesTheCircuit()
    {
        DatabaseOpenCircuit circuit = new(_clock, failureThreshold: 2, breakDuration: TimeSpan.FromSeconds(5));
        await FailToOpenAsync(circuit, SqlExceptions.Create(-2));
        await FailToOpenAsync(circuit, SqlExceptions.Create(-2));
        circuit.IsOpen.Should().BeTrue();

        _clock.Advance(TimeSpan.FromSeconds(5));
        FakeDbConnection connection = new();
        await DatabaseConnections.OpenAsync(connection, circuit, CancellationToken.None);

        connection.OpenCount.Should().Be(1);
        circuit.IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task ASuccess_ResetsTheCount()
    {
        DatabaseOpenCircuit circuit = new(_clock, failureThreshold: 2);
        await FailToOpenAsync(circuit, SqlExceptions.Create(53, severity: 20));
        await DatabaseConnections.OpenAsync(new FakeDbConnection(), circuit, CancellationToken.None);
        await FailToOpenAsync(circuit, SqlExceptions.Create(53, severity: 20));

        circuit.IsOpen.Should().BeFalse("failures must be consecutive");
    }

    [Fact]
    public async Task PoolWaitTimeouts_AndBugs_NeverOpenTheCircuit()
    {
        DatabaseOpenCircuit circuit = new(_clock, failureThreshold: 1);

        await FailToOpenAsync(circuit, new InvalidOperationException("Timeout expired... obtaining a connection from the pool."));
        await FailToOpenAsync(circuit, SqlExceptions.Create(208)); // a server answer, not an outage

        circuit.IsOpen.Should().BeFalse();
    }

    private static async Task FailToOpenAsync(DatabaseOpenCircuit circuit, Exception failure)
    {
        FakeDbConnection connection = new() { OpenException = failure };
        try
        {
            await DatabaseConnections.OpenAsync(connection, circuit, CancellationToken.None);
        }
        catch (Exception)
        {
            // expected: the test inspects the circuit
        }
    }

    /// <summary>A clock whose timestamp only moves when told.</summary>
    private sealed class SteppingClock : TimeProvider
    {
        private long _timestamp = 1_000_000;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan by)
        {
            _timestamp += by.Ticks;
        }
    }
}
