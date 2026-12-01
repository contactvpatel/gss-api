using GSS.Business.Services.Interfaces;

namespace GSS.Api.HostedServices;

/// <summary>
/// Delivers pending survey completions to host applications every <see cref="Interval"/>, and once an hour deletes
/// survey launches that ran out. Every pod runs it; a message is claimed before it is sent, so pods never send the
/// same one at once.
/// </summary>
public sealed partial class SurveyCompletionOutboxHostedService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<SurveyCompletionOutboxHostedService> logger) : BackgroundService
{
    /// <summary>Time between runs; also the wait before the first, so startup is not slowed.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>Time between two cleanups of run-out launches.</summary>
    public static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    /// <summary>Messages delivered per run, so one slow host cannot hold a run for long.</summary>
    public const int BatchSize = 50;

    private DateTimeOffset _nextCleanup = DateTimeOffset.MinValue;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        while (await WaitForNextRunAsync(timer, stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A failed run must not stop the host; the next run retries.
                LogRunFailed(ex);
            }
        }
    }

    /// <summary>One run: delivers due completions, and deletes run-out launches when the cleanup is due.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var completions = scope.ServiceProvider.GetRequiredService<ISurveyCompletionService>();
            int delivered = await completions.DeliverDueAsync(BatchSize, cancellationToken).ConfigureAwait(false);
            if (delivered > 0)
            {
                LogDelivered(delivered);
            }

            if (timeProvider.GetUtcNow() >= _nextCleanup)
            {
                _nextCleanup = timeProvider.GetUtcNow() + CleanupInterval;
                var launches = scope.ServiceProvider.GetRequiredService<ISurveyLaunchService>();
                int deleted = await launches.DeleteExpiredLaunchesAsync(cancellationToken).ConfigureAwait(false);
                if (deleted > 0)
                {
                    LogLaunchesDeleted(deleted);
                }
            }
        }
    }

    private static async Task<bool> WaitForNextRunAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(EventId = 2210, Level = LogLevel.Information, Message = "Delivered {Count} pending survey completions")]
    private partial void LogDelivered(int count);

    [LoggerMessage(EventId = 2211, Level = LogLevel.Information, Message = "Deleted {Count} expired survey launches")]
    private partial void LogLaunchesDeleted(int count);

    [LoggerMessage(EventId = 2212, Level = LogLevel.Error, Message = "Delivering survey completions failed; the next run retries")]
    private partial void LogRunFailed(Exception exception);
}
