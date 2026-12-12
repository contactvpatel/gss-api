using GSS.Business.Helpers;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Options;

namespace GSS.Api.HostedServices;

/// <summary>
/// Re-encrypts share link tokens made with an older key under the current one, once after startup and then every
/// <see cref="ShareLinkOptions.TokenRotationInterval"/>, so an old key can be removed from the configuration. The
/// token itself never changes. A row whose key is already gone cannot be opened and is skipped; each pass logs one warning per such key version with the row count. Only rows on an older key version than the current one are read (versions only grow). Every pod runs it; a
/// row another pod rotated first is simply no longer selected.
/// </summary>
public sealed partial class ShareLinkTokenRotationHostedService(
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    IOptions<ShareLinkOptions> options,
    TimeProvider timeProvider,
    ILogger<ShareLinkTokenRotationHostedService> logger) : BackgroundService
{
    /// <summary>Rows per read, so one pass holds no long query or transaction.</summary>
    public const int BatchSize = 100;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Migrations run while the host starts; the first pass waits until the application is ready for requests.
        if (!await WaitForStartedAsync(stoppingToken))
        {
            return;
        }

        await RunPassAsync(stoppingToken);

        using var timer = new PeriodicTimer(options.Value.TokenRotationInterval, timeProvider);
        while (await WaitForNextRunAsync(timer, stoppingToken))
        {
            await RunPassAsync(stoppingToken);
        }
    }

    /// <summary>One pass that never throws: a failure is logged and the next pass retries.</summary>
    public async Task RunPassAsync(CancellationToken cancellationToken)
    {
        try
        {
            int rotated = await RotateAsync(cancellationToken);
            if (rotated > 0)
            {
                LogRotated(rotated);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            // A failed pass must not stop the host (an unhandled exception in a BackgroundService does).
            LogPassFailed(ex);
        }
    }

    /// <summary>Rotates every row on an older key, in batches by ID. Returns the rows re-encrypted.</summary>
    public async Task<int> RotateAsync(CancellationToken cancellationToken)
    {
        int rotated = 0;
        int afterId = 0;

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var repository = scope.ServiceProvider.GetRequiredService<ISurveyShareLinkRepository>();
            var protector = scope.ServiceProvider.GetRequiredService<IShareLinkTokenProtector>();
            byte currentVersion = options.Value.TokenKeyVersion;
            // Rows whose key was removed from the configuration, by key version: one warning per version per pass.
            SortedDictionary<byte, int> keyMissing = [];

            while (true)
            {
                var batch = await repository.GetNeedingRotationAsync(currentVersion, BatchSize, afterId, cancellationToken)
                    .ConfigureAwait(false);
                if (batch.Count == 0)
                {
                    break;
                }

                foreach (var link in batch)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    afterId = link.SurveyShareLinkId;

                    string? token = protector.Reveal(link.SurveyShareLinkId, link.TokenCipher, link.TokenKeyVersion);
                    if (token is null)
                    {
                        if (!options.Value.TokenKeys.ContainsKey(link.TokenKeyVersion))
                        {
                            keyMissing[link.TokenKeyVersion] = keyMissing.GetValueOrDefault(link.TokenKeyVersion) + 1;
                        }
                        else
                        {
                            // Never the token: only which row and which key.
                            LogCannotOpen(link.SurveyShareLinkId, link.TokenKeyVersion);
                        }

                        continue;
                    }

                    // Reveal just encoded these bytes, so parsing cannot fail.
                    ShareLinkTokens.TryParse(token, out byte[] raw);
                    var (cipher, keyVersion) = protector.Protect(link.SurveyShareLinkId, raw);
                    if (await repository.UpdateTokenCipherAsync(link.SurveyShareLinkId, link.TokenKeyVersion, cipher, keyVersion, cancellationToken)
                            .ConfigureAwait(false))
                    {
                        rotated++;
                    }
                }
            }

            foreach ((byte version, int count) in keyMissing)
            {
                LogKeyMissing(count, version);
            }
        }

        return rotated;
    }

    private async Task<bool> WaitForStartedAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource();
        await using var startedRegistration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await using var stoppingRegistration = stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        try
        {
            await started.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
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

    [LoggerMessage(EventId = 2210, Level = LogLevel.Information, Message = "Re-encrypted {Count} share link tokens with the current key")]
    private partial void LogRotated(int count);

    [LoggerMessage(EventId = 2211, Level = LogLevel.Error, Message = "Share link token rotation failed; the next pass retries")]
    private partial void LogPassFailed(Exception exception);

    [LoggerMessage(EventId = 2213, Level = LogLevel.Warning, Message = "{Count} share links are encrypted with key version {KeyVersion}, which is not configured: their URLs cannot be shown and they cannot be rotated; restore ShareLinks:TokenKeys:{KeyVersion}")]
    private partial void LogKeyMissing(int count, byte keyVersion);

    [LoggerMessage(EventId = 2212, Level = LogLevel.Warning, Message = "Share link {LinkId} cannot be rotated: its key version {KeyVersion} is not configured or its cipher is invalid")]
    private partial void LogCannotOpen(int linkId, byte keyVersion);
}
