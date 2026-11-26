using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyEntity"/> data access.
/// </summary>
public interface ISurveyEntityRepository : IRepository<SurveyEntity>
{
    /// <summary>Active coverage rows of the survey, by ID.</summary>
    Task<IReadOnlyList<SurveyEntity>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>True if the coverage row (deleted or not) belongs to the survey.</summary>
    Task<bool> BelongsToSurveyAsync(int surveyEntityId, int surveyId, CancellationToken cancellationToken = default);
}
