using Microsoft.Extensions.Logging;

namespace GSS.UnitTests.Common.Fakes;

/// <summary>An <see cref="ILogger{T}"/> that keeps what was logged, so a test can count warnings by event.</summary>
public sealed class CapturingLogger<T> : ILogger<T>
{
    /// <summary>Every entry, in order.</summary>
    public List<LogEntry> Entries { get; } = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Entries.Add(new LogEntry(logLevel, eventId.Id, formatter(state, exception)));
    }

    /// <summary>One logged entry.</summary>
    public sealed record LogEntry(LogLevel Level, int EventId, string Message);
}
