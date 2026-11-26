using GSS.Core.Entities;
using GSS.Core.Interfaces;

namespace GSS.Business.Helpers;

/// <summary>How a write to a survey's child rows starts.</summary>
internal static class SurveyLocking
{
    /// <summary>
    /// The active survey, its row locked for the rest of the transaction so that writers of one survey run one after
    /// the other; null when there is none.
    /// </summary>
    public static async Task<Survey?> LockAndGetAsync(
        this ISurveyRepository repository, int surveyId, CancellationToken cancellationToken)
    {
        return await repository.LockAsync(surveyId, cancellationToken).ConfigureAwait(false)
            ? await repository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false)
            : null;
    }
}
