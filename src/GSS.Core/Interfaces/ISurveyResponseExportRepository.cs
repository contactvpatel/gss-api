using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Reads what a response export writes (the legacy response tables, read only) and keeps the background exports
/// (<c>dbo.SurveyResponseExport</c>).
/// </summary>
public interface ISurveyResponseExportRepository
{
    /// <summary>How many active responses the survey has.</summary>
    Task<int> CountResponsesAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>The survey's active responses in arrival order (<c>SurveyResponseId</c>), with their entity names.</summary>
    Task<IReadOnlyList<SurveyResponseRow>> GetResponsesAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>The active answers of the responses, by response then answer ID.</summary>
    Task<IReadOnlyList<SurveyResponseAnswerRecord>> GetAnswersAsync(IReadOnlyList<int> surveyResponseIds, CancellationToken cancellationToken = default);

    /// <summary>The names <c>dbo.Response</c> holds for the options, deleted ones too; unknown ones are left out.</summary>
    Task<IReadOnlyDictionary<int, string>> GetOptionNamesAsync(IReadOnlyList<int> responseIds, CancellationToken cancellationToken = default);

    /// <summary>Adds an export; returns it with its ID.</summary>
    Task<SurveyResponseExportRecord> AddAsync(SurveyResponseExportRecord export, CancellationToken cancellationToken = default);

    /// <summary>The person's queued or running export of the survey in the format; null when there is none.</summary>
    Task<SurveyResponseExportRecord?> FindPendingAsync(int surveyId, int requestedBy, string format, CancellationToken cancellationToken = default);

    /// <summary>The person's exports of the survey not expired at <paramref name="nowUtc"/>, newest first.</summary>
    Task<IReadOnlyList<SurveyResponseExportRecord>> ListAsync(int surveyId, int requestedBy, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>The file of the person's ready export of the survey, not expired; null otherwise.</summary>
    Task<SurveyResponseExportFile?> GetFileAsync(int surveyResponseExportId, int surveyId, int requestedBy, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Queued exports that are due, and running ones whose lease ran out, oldest due first.</summary>
    Task<IReadOnlyList<SurveyResponseExportRecord>> GetDueAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims a due export: sets it running until <paramref name="leaseUntilUtc"/> and counts the attempt. False when
    /// another pod claimed it first or it is no longer due.
    /// </summary>
    Task<bool> TryClaimAsync(int surveyResponseExportId, DateTime nowUtc, DateTime leaseUntilUtc, CancellationToken cancellationToken = default);

    /// <summary>Stores a built export's file and makes it ready.</summary>
    Task CompleteAsync(int surveyResponseExportId, SurveyResponseExportFile file, int responseCount, DateTime completedAtUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a failed attempt: queued again at <paramref name="nextAttemptAtUtc"/>, or failed for good when
    /// <paramref name="failedAtUtc"/> is set. The error is cut to 400 characters. Only the attempt that holds the export
    /// (still running, claimed as <paramref name="attempt"/>) writes: a later attempt that took over its lease, or one
    /// that completed it, stands. Returns whether it was recorded.
    /// </summary>
    Task<bool> RecordFailureAsync(
        int surveyResponseExportId, int attempt, string error, DateTime nextAttemptAtUtc, DateTime? failedAtUtc, CancellationToken cancellationToken = default);

    /// <summary>Deletes up to <paramref name="limit"/> exports expired at <paramref name="nowUtc"/>; returns how many.</summary>
    Task<int> DeleteExpiredAsync(DateTime nowUtc, int limit, CancellationToken cancellationToken = default);
}
