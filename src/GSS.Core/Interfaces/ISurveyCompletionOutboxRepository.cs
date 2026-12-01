using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Completion requests owed to host applications (<c>dbo.SurveyCompletionOutbox</c>).
/// </summary>
public interface ISurveyCompletionOutboxRepository
{
    /// <summary>Stores the message (joining the open transaction, if any) and sets its identity.</summary>
    Task<SurveyCompletionMessage> AddAsync(SurveyCompletionMessage message, CancellationToken cancellationToken = default);

    /// <summary>The message, or null.</summary>
    Task<SurveyCompletionMessage?> GetAsync(int surveyCompletionOutboxId, CancellationToken cancellationToken = default);

    /// <summary>Up to <paramref name="limit"/> pending messages due at <paramref name="nowUtc"/>, oldest due first.</summary>
    Task<IReadOnlyList<SurveyCompletionMessage>> GetDueAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims a pending message that is due at <paramref name="nowUtc"/> by moving its next attempt to
    /// <paramref name="leaseUntilUtc"/>, so no other pod sends it meanwhile. False when it is not pending or not due
    /// (delivered, given up, or claimed by another pod).
    /// </summary>
    Task<bool> TryClaimAsync(
        int surveyCompletionOutboxId, DateTime nowUtc, DateTime leaseUntilUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records one delivery: delivered (<paramref name="deliveredAtUtc"/>), to be retried at
    /// <paramref name="nextAttemptAtUtc"/>, or given up (<paramref name="failedAtUtc"/>).
    /// </summary>
    Task RecordAttemptAsync(
        int surveyCompletionOutboxId,
        int attempts,
        DateTime? deliveredAtUtc,
        DateTime nextAttemptAtUtc,
        DateTime? failedAtUtc,
        string? lastError,
        CancellationToken cancellationToken = default);
}
