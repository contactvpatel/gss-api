using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Read-only aggregates of a survey's saved answers (<c>dbo.SurveyResponse</c> and <c>dbo.SurveyResponseAnswer</c>,
/// the legacy tables), for its response summary.
/// </summary>
public interface ISurveyResultsRepository
{
    /// <summary>Adds up the survey's active responses and answers in one database round trip.</summary>
    Task<SurveyResultsAggregate> GetAsync(SurveyResultsQuery query, CancellationToken cancellationToken = default);
}
