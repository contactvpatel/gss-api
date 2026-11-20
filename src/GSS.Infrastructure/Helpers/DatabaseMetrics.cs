using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Diagnostics.Tracing;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Database connection metrics on the <see cref="MeterName"/> meter, exported through
/// <c>OpenTelemetryOptions:Meters</c>. SqlClient publishes no <see cref="Meter"/>, only EventCounters on
/// <see cref="SqlClientEventSourceName"/>: an in-process listener republishes them as observable instruments (process
/// totals over every pool: request, health-check and migration). <see cref="DatabaseConnections"/> adds what SqlClient
/// does not count: the time a request waits for a pooled connection, pool waits that time out, and circuit openings.
/// Names follow the OpenTelemetry database client conventions where one matches exactly.
/// </summary>
public static class DatabaseMetrics
{
    /// <summary>The meter to list in <c>OpenTelemetryOptions:Meters</c>.</summary>
    public const string MeterName = "GSS.Database";

    /// <summary>SqlClient's EventSource.</summary>
    public const string SqlClientEventSourceName = "Microsoft.Data.SqlClient.EventSource";

    /// <summary>How often SqlClient reports its counters to the listener, in seconds.</summary>
    public const int CounterIntervalSeconds = 5;

    /// <summary>The level the listener enables SqlClient's EventSource at: counters only, none of its trace events.</summary>
    public const EventLevel ListenerLevel = EventLevel.Critical;

    private static readonly Meter Meter = new(MeterName);

    private static readonly Histogram<double> WaitTime = Meter.CreateHistogram<double>(
        "db.client.connection.wait_time", "s", "Time a request waited to obtain an open connection (pool wait, or a new connection's login).");

    private static readonly Counter<long> Timeouts = Meter.CreateCounter<long>(
        "db.client.connection.timeouts", "{timeout}", "Opens that gave up waiting for a free pooled connection (answered 503).");

    private static readonly Counter<long> CircuitOpenings = Meter.CreateCounter<long>(
        "gss.db.client.connection.circuit_openings", "{opening}", "Times repeated unreachable-server failures opened the fail-fast circuit.");

    private static readonly Counter<long> CircuitRejections = Meter.CreateCounter<long>(
        "gss.db.client.connection.circuit_rejections", "{open}", "Opens failed at once because the circuit was open.");

    private static readonly SqlClientCounters Counters = new();

    private static int s_started;

    static DatabaseMetrics()
    {
        // OpenTelemetry semantic convention: connections by state.
        Meter.CreateObservableGauge(
            "db.client.connection.count",
            () => new[]
            {
                new Measurement<long>(Counters.Gauge("number-of-active-connections"), new KeyValuePair<string, object?>("db.client.connection.state", "used")),
                new Measurement<long>(Counters.Gauge("number-of-free-connections"), new KeyValuePair<string, object?>("db.client.connection.state", "idle"))
            },
            "{connection}",
            "Pooled connections in use and idle, over every pool of the process.");

        Meter.CreateObservableGauge("sqlclient.connections.pooled", () => Counters.Gauge("number-of-pooled-connections"), "{connection}", "Connections held by the pools.");
        Meter.CreateObservableGauge("sqlclient.connections.non_pooled", () => Counters.Gauge("number-of-non-pooled-connections"), "{connection}", "Open connections outside any pool (e.g. the migration lock).");
        Meter.CreateObservableGauge("sqlclient.connections.stasis", () => Counters.Gauge("number-of-stasis-connections"), "{connection}", "Connections waiting for a transaction to end before returning to the pool.");
        Meter.CreateObservableGauge("sqlclient.connections.active_hard", () => Counters.Gauge("active-hard-connections"), "{connection}", "Physical connections open to the server.");
        Meter.CreateObservableGauge("sqlclient.pools.active", () => Counters.Gauge("number-of-active-connection-pools"), "{pool}", "Connection pools in use.");
        Meter.CreateObservableCounter("sqlclient.connections.hard_connects", () => Counters.Total("hard-connects"), "{connection}", "Physical connections opened (logins). Rising under steady load means pool churn.");
        Meter.CreateObservableCounter("sqlclient.connections.hard_disconnects", () => Counters.Total("hard-disconnects"), "{connection}", "Physical connections closed.");
        Meter.CreateObservableCounter("sqlclient.connections.reclaimed", () => Counters.Total("number-of-reclaimed-connections"), "{connection}", "Connections reclaimed by the garbage collector: a code path did not dispose its connection.");
    }

    /// <summary>Starts listening to SqlClient's counters (once per process; later calls do nothing).</summary>
    public static void EnsureStarted()
    {
        if (Interlocked.Exchange(ref s_started, 1) == 0)
        {
            Counters.Start();
        }
    }

    /// <summary>Records how long an open took (a pool wait, or a new physical connection's login).</summary>
    public static void RecordWait(TimeSpan elapsed)
    {
        WaitTime.Record(elapsed.TotalSeconds);
    }

    /// <summary>Counts an open that gave up waiting for a pooled connection.</summary>
    public static void RecordTimeout()
    {
        Timeouts.Add(1);
    }

    /// <summary>Counts the circuit opening.</summary>
    public static void RecordCircuitOpened()
    {
        CircuitOpenings.Add(1);
    }

    /// <summary>Counts an open failed at once by the open circuit.</summary>
    public static void RecordCircuitRejection()
    {
        CircuitRejections.Add(1);
    }

    /// <summary>The last reported value of a SqlClient gauge counter (0 before the first report).</summary>
    public static long SqlClientGauge(string counterName)
    {
        return Counters.Gauge(counterName);
    }

    /// <summary>Feeds one counter report, as the listener does (tests).</summary>
    public static void Record(string counterName, string counterType, double value)
    {
        Counters.Record(counterName, counterType, value);
    }

    /// <summary>
    /// Keeps SqlClient's latest gauge values ("Mean" counters) and running totals of its per-interval increments
    /// ("Sum" counters).
    /// </summary>
    private sealed class SqlClientCounters : EventListener
    {
        private readonly ConcurrentDictionary<string, long> _gauges = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, long> _totals = new(StringComparer.Ordinal);
        private volatile bool _enabled;
        private EventSource? _pending;

        public void Start()
        {
            _enabled = true;
            if (Interlocked.Exchange(ref _pending, null) is { } source)
            {
                Enable(source);
            }
        }

        public long Gauge(string name)
        {
            return _gauges.TryGetValue(name, out long value) ? value : 0;
        }

        public long Total(string name)
        {
            return _totals.TryGetValue(name, out long value) ? value : 0;
        }

        public void Record(string name, string counterType, double value)
        {
            long rounded = (long)Math.Round(value);
            if (string.Equals(counterType, "Sum", StringComparison.Ordinal))
            {
                _totals.AddOrUpdate(name, rounded, (_, total) => total + rounded);
            }
            else
            {
                _gauges[name] = rounded;
            }
        }

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (!string.Equals(eventSource.Name, SqlClientEventSourceName, StringComparison.Ordinal))
            {
                return;
            }

            // Called from the base constructor for sources that already exist, before Start: enable it then.
            if (_enabled)
            {
                Enable(eventSource);
            }
            else
            {
                _pending = eventSource;
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            if (eventData.EventName != "EventCounters" || eventData.Payload is not [IDictionary<string, object?> payload, ..])
            {
                return;
            }

            if (payload.TryGetValue("Name", out object? name) && name is string counterName
                && payload.TryGetValue("CounterType", out object? type) && type is string counterType
                && payload.TryGetValue(counterType == "Sum" ? "Increment" : "Mean", out object? value) && value is double number)
            {
                Record(counterName, counterType, number);
            }
        }

        private void Enable(EventSource eventSource)
        {
            // Critical, not Informational: a keyword mask of None means every keyword, so Informational would switch on
            // SqlClient's whole trace (Trace, Scope, PoolerTrace, SNI: about 137 events and 60 KB allocated per query,
            // measured). Counter payloads are written at LogAlways and arrive at any level; SqlClient writes no
            // Critical events.
            EnableEvents(eventSource, ListenerLevel, EventKeywords.None, new Dictionary<string, string?>
            {
                ["EventCounterIntervalSec"] = CounterIntervalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });
        }
    }
}
