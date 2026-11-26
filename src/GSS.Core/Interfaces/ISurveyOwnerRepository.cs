using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyOwner"/> data access.
/// </summary>
public interface ISurveyOwnerRepository : IRepository<SurveyOwner>
{
    /// <summary>Active owners of the survey, by ID.</summary>
    Task<IReadOnlyList<SurveyOwner>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);
}
