namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Delivers the completion requests of the outbox to host applications, retrying failures with growing delays.
/// </summary>
public interface ISurveyCompletionService
{
    /// <summary>
    /// Delivers one message now if it is pending and due, waiting at most <paramref name="timeout"/>. True when the host
    /// accepted it; false when it failed (a retry is scheduled), was not due, or another pod is sending it.
    /// </summary>
    Task<bool> TryDeliverAsync(int surveyCompletionOutboxId, TimeSpan timeout, CancellationToken cancellationToken = default);

    /// <summary>Delivers up to <paramref name="limit"/> due messages, one after another; returns how many were delivered.</summary>
    Task<int> DeliverDueAsync(int limit, CancellationToken cancellationToken = default);
}
