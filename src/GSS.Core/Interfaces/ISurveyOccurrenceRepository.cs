using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyOccurrence"/> data access.
/// </summary>
public interface ISurveyOccurrenceRepository : IRepository<SurveyOccurrence>
{
    /// <summary>Active occurrences of the survey's active assignments ending from one date to the other, both included, by ID.</summary>
    Task<IReadOnlyList<SurveyOccurrence>> GetBySurveyAsync(
        int surveyId, DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The distinct end dates of those occurrences, whenever they end, oldest first.</summary>
    Task<IReadOnlyList<DateTime>> GetEndDatesAsync(int surveyId, CancellationToken cancellationToken = default);
}
