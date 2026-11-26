using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A Karyakar Report survey's coverage. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyCoverageService
{
    /// <summary>The coverage rows with their names.</summary>
    Task<Result<SurveyCoverageDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>The picker lists for the schedule's geo level, narrowed by the selection.</summary>
    Task<Result<SurveyCoverageOptionsDto>> GetOptionsAsync(
        int surveyId, SurveyCoverageSelectionDto selection, CancellationToken cancellationToken = default);

    /// <summary>Adds the rows of a selection that the survey does not have yet.</summary>
    Task<Result<SurveyCoverageAddedDto>> AddAsync(
        int surveyId, SurveyCoverageSelectionDto selection, CancellationToken cancellationToken = default);

    /// <summary>Deletes one row of the survey.</summary>
    Task<Result<int>> DeleteAsync(int surveyId, int surveyEntityId, CancellationToken cancellationToken = default);
}
