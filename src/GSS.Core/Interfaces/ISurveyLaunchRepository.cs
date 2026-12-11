using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Survey launches (<c>dbo.SurveyLaunch</c>). Not an entity: no soft delete, no audit columns.
/// </summary>
public interface ISurveyLaunchRepository
{
    /// <summary>Stores the launch and sets its identity.</summary>
    Task<SurveyLaunchRecord> AddAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken = default);

    /// <summary>The launch with the key if it runs out after <paramref name="nowUtc"/>, else null.</summary>
    Task<SurveyLaunchRecord?> GetActiveAsync(Guid launchKey, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a public launch used at <paramref name="nowUtc"/> if it was not yet and has not run out; true for exactly
    /// one caller, however many race (a public launch accepts one response). Always false for a launch of another
    /// source, an expired one or an unknown key.
    /// </summary>
    Task<bool> TryConsumeAsync(Guid launchKey, DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Deletes up to <paramref name="batchSize"/> launches that ran out before <paramref name="beforeUtc"/>; returns how many.</summary>
    Task<int> DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default);
}
