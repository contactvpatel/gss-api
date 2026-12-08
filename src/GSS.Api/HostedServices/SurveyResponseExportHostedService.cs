using GSS.Business.Services.Interfaces;

namespace GSS.Api.HostedServices;

/// <summary>
/// Builds queued response exports every <see cref="Interval"/>, one per run, and once an hour deletes expired ones.
/// Every pod runs it; an export is claimed before it is built, so pods never build the same one.
/// </summary>
public sealed partial class SurveyResponseExportHostedService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<SurveyResponseExportHostedService> logger) : BackgroundService
{
    /// <summary>Time between runs; also the wait before the first, so startup is not slowed.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    /// <summary>Time between two cleanups of expired exports.</summary>
    public static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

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

    /// <summary>One run: builds one due export, and deletes expired ones when the cleanup is due.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var exports = scope.ServiceProvider.GetRequiredService<ISurveyResponseExportService>();
            await exports.RunDueAsync(cancellationToken).ConfigureAwait(false);

            if (timeProvider.GetUtcNow() >= _nextCleanup)
            {
                _nextCleanup = timeProvider.GetUtcNow() + CleanupInterval;
                int deleted = await exports.DeleteExpiredAsync(cancellationToken).ConfigureAwait(false);
                if (deleted > 0)
                {
                    LogDeleted(deleted);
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

    [LoggerMessage(EventId = 2220, Level = LogLevel.Information, Message = "Deleted {Count} expired response exports")]
    private partial void LogDeleted(int count);

    [LoggerMessage(EventId = 2221, Level = LogLevel.Error, Message = "Building response exports failed; the next run retries")]
    private partial void LogRunFailed(Exception exception);
}
