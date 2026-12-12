using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyShareLink"/> data access. Reads skip deleted links; revoked (inactive) ones are returned.
/// </summary>
public interface ISurveyShareLinkRepository : IRepository<SurveyShareLink>
{
    /// <summary>The link whose token hashes to <paramref name="hash"/>, or null.</summary>
    Task<SurveyShareLink?> GetByTokenHashAsync(byte[] hash, CancellationToken cancellationToken = default);

    /// <summary>The link marking its launches and responses with <paramref name="applicationId"/>, or null.</summary>
    Task<SurveyShareLink?> GetByApplicationIdAsync(Guid applicationId, CancellationToken cancellationToken = default);

    /// <summary>The survey's links, oldest first.</summary>
    Task<IReadOnlyList<SurveyShareLink>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the token's cipher and key version (a new link's cipher needs its ID, so it follows the insert; key
    /// rotation rewrites it), only while the row is still on <paramref name="fromKeyVersion"/>. False when the link is
    /// deleted or missing, or another writer (a pod rotating the same row) changed its key version first: a lost race
    /// is not an error.
    /// </summary>
    Task<bool> UpdateTokenCipherAsync(
        int id, byte fromKeyVersion, byte[] cipher, byte keyVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// The <c>ApplicationId</c> of every signed-in link the survey ever had, revoked and soft-deleted ones included:
    /// their responses stay, so the person's one response must still be found through them. For the person lookup
    /// only; never to decide whether a link opens.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetSsoApplicationIdsAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Up to <paramref name="take"/> links, by ID, whose cipher was made with a key version older than <paramref name="currentVersion"/>
    /// (versions only grow; a row on a newer version than this pod's current is another pod's, mid-rollout),
    /// starting after <paramref name="afterId"/> (a cursor, so a row the rotation cannot open is not read again).
    /// </summary>
    Task<IReadOnlyList<SurveyShareLink>> GetNeedingRotationAsync(
        byte currentVersion, int take, int afterId = 0, CancellationToken cancellationToken = default);
}
