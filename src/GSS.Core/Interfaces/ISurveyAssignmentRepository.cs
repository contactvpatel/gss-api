using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyAssignment"/> data access.
/// </summary>
public interface ISurveyAssignmentRepository : IRepository<SurveyAssignment>
{
    /// <summary>Active assignments of the survey, by ID.</summary>
    Task<IReadOnlyList<SurveyAssignment>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);
}
