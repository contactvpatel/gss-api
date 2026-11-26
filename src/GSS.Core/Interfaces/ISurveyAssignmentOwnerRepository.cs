using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyAssignmentOwner"/> data access.
/// </summary>
public interface ISurveyAssignmentOwnerRepository : IRepository<SurveyAssignmentOwner>
{
    /// <summary>Active owners of the survey's active assignments, by ID.</summary>
    Task<IReadOnlyList<SurveyAssignmentOwner>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);
}
