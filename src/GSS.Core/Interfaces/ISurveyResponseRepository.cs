using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Saved answers (<c>dbo.SurveyResponse</c> and <c>dbo.SurveyResponseAnswer</c>, the legacy tables). Writes name their
/// audit user, since respondents need not be signed in. Lock and writes run in the caller's Unit of Work.
/// </summary>
public interface ISurveyResponseRepository
{
    /// <summary>
    /// Holds, until the transaction ends, an exclusive lock on one lookup, so two saves of the same answers run one
    /// after the other and the second updates what the first created. Needs an open Unit of Work transaction.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open, or the server refused the lock for a reason other than a timeout.</exception>
    /// <exception cref="GSS.Core.Exceptions.DatabaseException">The wait ran out (<c>DatabaseFailure.Timeout</c>, answered 503).</exception>
    Task LockAsync(SurveyResponseLookup lookup, CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds, until the transaction ends, an exclusive application lock named <paramref name="resource"/> (at most 255
    /// characters), waiting as <see cref="LockAsync(SurveyResponseLookup, CancellationToken)"/> does. Needs an open
    /// Unit of Work transaction.
    /// </summary>
    /// <exception cref="InvalidOperationException">No transaction is open, or the server refused the lock for a reason other than a timeout.</exception>
    /// <exception cref="GSS.Core.Exceptions.DatabaseException">The wait ran out (<c>DatabaseFailure.Timeout</c>, answered 503).</exception>
    Task LockResourceAsync(string resource, CancellationToken cancellationToken = default);

    /// <summary>The first active response matching the lookup, or null.</summary>
    Task<SurveyResponseRecord?> FindAsync(SurveyResponseLookup lookup, CancellationToken cancellationToken = default);

    /// <summary>
    /// The person's active response to the survey through any of the share links (<paramref name="applicationIds"/>): the
    /// one with the lowest ID. Matches <c>CreatedBy</c>, not <c>PersonId</c>, which an anonymous answer leaves null.
    /// </summary>
    Task<SurveyResponseRecord?> FindLinkResponseAsync(
        int surveyId, IReadOnlyList<Guid> applicationIds, int personId, CancellationToken cancellationToken = default);

    /// <summary>
    /// How many active responses the survey has for each application ID; an ID without responses is absent from the result.
    /// </summary>
    Task<Dictionary<Guid, int>> CountByApplicationIdsAsync(
        int surveyId, IReadOnlyList<Guid> applicationIds, CancellationToken cancellationToken = default);

    /// <summary>The response's active answers.</summary>
    Task<IReadOnlyList<SurveyResponseAnswerRecord>> GetAnswersAsync(int surveyResponseId, CancellationToken cancellationToken = default);

    /// <summary>Inserts the response; sets its identity.</summary>
    Task<SurveyResponseRecord> AddAsync(SurveyResponseRecord response, CancellationToken cancellationToken = default);

    /// <summary>Writes the response's person, last-update time and user.</summary>
    Task UpdateAsync(SurveyResponseRecord response, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves answers: those with an ID are updated (answer, time, user), the others inserted with the time and user.
    /// </summary>
    Task SaveAnswersAsync(
        IReadOnlyList<SurveyResponseAnswerRecord> answers, int userId, DateTime nowUtc, CancellationToken cancellationToken = default);
}
