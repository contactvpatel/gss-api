namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Fail-fast for connection opens to one server. After <see cref="FailureThreshold"/> consecutive opens fail because
/// the server is unreachable or does not accept the login in time, opens fail at once for
/// <see cref="BreakDuration"/> instead of each request waiting the connect timeout: during an outage at 1000 req/s
/// that would be thousands of requests in flight per pod. After the break, opens are tried again; one success closes
/// the circuit, repeated failures open it again. Pool waits (overload, not an outage) never count.
/// </summary>
public sealed class DatabaseOpenCircuit(TimeProvider clock, int failureThreshold = DatabaseOpenCircuit.DefaultFailureThreshold, TimeSpan? breakDuration = null)
{
    /// <summary>Consecutive failed opens that open the circuit.</summary>
    public const int DefaultFailureThreshold = 5;

    /// <summary>How long an open circuit fails opens at once. Short, so a recovered server is used again within seconds.</summary>
    public static readonly TimeSpan DefaultBreakDuration = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _breakDuration = breakDuration ?? DefaultBreakDuration;
    private int _consecutiveFailures;
    private long _openUntilTimestamp;

    /// <summary>Consecutive failed opens that open the circuit.</summary>
    public int FailureThreshold { get; } = failureThreshold;

    /// <summary>How long the circuit stays open.</summary>
    public TimeSpan BreakDuration => _breakDuration;

    /// <summary>True while opens should fail at once.</summary>
    public bool IsOpen => clock.GetTimestamp() < Volatile.Read(ref _openUntilTimestamp);

    /// <summary>An open succeeded: the server is reachable, so the count starts again.</summary>
    public void RecordSuccess()
    {
        if (Volatile.Read(ref _consecutiveFailures) != 0)
        {
            Interlocked.Exchange(ref _consecutiveFailures, 0);
        }
    }

    /// <summary>
    /// An open failed because the server was unreachable; the threshold-th failure opens the circuit. True when this
    /// failure opened it.
    /// </summary>
    public bool RecordFailure()
    {
        if (Interlocked.Increment(ref _consecutiveFailures) < FailureThreshold)
        {
            return false;
        }

        Interlocked.Exchange(ref _consecutiveFailures, 0);
        long openUntil = clock.GetTimestamp() + (long)(_breakDuration.TotalSeconds * clock.TimestampFrequency);
        Volatile.Write(ref _openUntilTimestamp, openUntil);
        return true;
    }
}
