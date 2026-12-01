using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Services;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// Delivers outbox messages. A message is claimed first (its next attempt moved past the send), so two pods never send
/// it at the same time; a host still receives a completion more than once when a save is repeated, as it did from the
/// old app, so hosts upsert by response.
/// </summary>
public partial class SurveyCompletionService(
    ISurveyCompletionOutboxRepository outboxRepository,
    ISurveyCallbackService callbackService,
    IOptions<SurveyCallbackOptions> options,
    TimeProvider timeProvider,
    ILogger<SurveyCompletionService> logger) : ISurveyCompletionService
{
    /// <summary>How long a claimed message is kept from other pods while it is being sent.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>Longest wait between two attempts.</summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromHours(1);

    /// <inheritdoc />
    public async Task<bool> TryDeliverAsync(int surveyCompletionOutboxId, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        if (!await outboxRepository.TryClaimAsync(surveyCompletionOutboxId, now, now + Lease, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var message = await outboxRepository.GetAsync(surveyCompletionOutboxId, cancellationToken).ConfigureAwait(false);
        if (message is null)
        {
            return false;
        }

        int attempt = message.Attempts + 1;
        string? error = null;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            deadline.CancelAfter(timeout);
            try
            {
                await callbackService.SendAsync(message.ApplicationId, message.PayloadJson, deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested)
            {
                // Our deadline, or the request ending: either way the outbox retries.
                error = $"No answer within {timeout.TotalSeconds:0.#} s.";
            }
            catch (ExternalServiceException ex)
            {
                error = ex.Message;
            }
            catch (InvalidOperationException ex)
            {
                // No hook configured (any more) for the application.
                error = ex.Message;
            }
        }

        // Recorded even when the request was cancelled meanwhile, so the claim does not just run out.
        DateTime done = timeProvider.GetUtcNow().UtcDateTime;
        if (error is null)
        {
            await outboxRepository.RecordAttemptAsync(
                message.SurveyCompletionOutboxId, attempt, done, done, null, null, CancellationToken.None).ConfigureAwait(false);
            LogDelivered(message.SurveyCompletionOutboxId, message.SurveyResponseId, message.ApplicationId, attempt);
            return true;
        }

        if (attempt >= options.Value.MaxAttempts)
        {
            await outboxRepository.RecordAttemptAsync(
                message.SurveyCompletionOutboxId, attempt, null, done, done, error, CancellationToken.None).ConfigureAwait(false);
            LogGivenUp(message.SurveyCompletionOutboxId, message.SurveyResponseId, message.ApplicationId, attempt, error);
            return false;
        }

        DateTime next = done + Delay(attempt);
        await outboxRepository.RecordAttemptAsync(
            message.SurveyCompletionOutboxId, attempt, null, next, null, error, CancellationToken.None).ConfigureAwait(false);
        LogRetrying(message.SurveyCompletionOutboxId, message.SurveyResponseId, message.ApplicationId, attempt, next, error);
        return false;
    }

    /// <inheritdoc />
    public async Task<int> DeliverDueAsync(int limit, CancellationToken cancellationToken = default)
    {
        var due = await outboxRepository.GetDueAsync(timeProvider.GetUtcNow().UtcDateTime, limit, cancellationToken).ConfigureAwait(false);
        int delivered = 0;
        foreach (var message in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryDeliverAsync(message.SurveyCompletionOutboxId, options.Value.InlineTimeout * 2, cancellationToken).ConfigureAwait(false))
            {
                delivered++;
            }
        }

        return delivered;
    }

    /// <summary>30 s after the first failure, doubling, at most <see cref="MaxDelay"/>.</summary>
    public static TimeSpan Delay(int attempt)
    {
        double seconds = 30 * Math.Pow(2, Math.Clamp(attempt - 1, 0, 16));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxDelay.TotalSeconds));
    }

    [LoggerMessage(EventId = 3200, Level = LogLevel.Information,
        Message = "Survey completion {OutboxId} for response {SurveyResponseId} delivered to application {ApplicationId} on attempt {Attempt}")]
    private partial void LogDelivered(int outboxId, int surveyResponseId, Guid applicationId, int attempt);

    [LoggerMessage(EventId = 3201, Level = LogLevel.Warning,
        Message = "Survey completion {OutboxId} for response {SurveyResponseId} to application {ApplicationId} failed on attempt {Attempt}; retrying at {NextAttemptAt}: {Error}")]
    private partial void LogRetrying(int outboxId, int surveyResponseId, Guid applicationId, int attempt, DateTime nextAttemptAt, string error);

    [LoggerMessage(EventId = 3202, Level = LogLevel.Error,
        Message = "Survey completion {OutboxId} for response {SurveyResponseId} to application {ApplicationId} given up after {Attempt} attempts: {Error}")]
    private partial void LogGivenUp(int outboxId, int surveyResponseId, Guid applicationId, int attempt, string error);
}
