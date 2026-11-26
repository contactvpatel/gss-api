using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Assigns a published Karyakar Report survey to the holders of its owner roles.
/// </summary>
public interface ISurveyAssignmentService
{
    /// <summary>The months the survey can be assigned for.</summary>
    Task<Result<IReadOnlyList<SurveyAssignmentPeriodDto>>> GetPeriodsAsync(
        int surveyId, CancellationToken cancellationToken = default);

    /// <summary>What assigning the periods would add; writes nothing.</summary>
    Task<Result<SurveyAssignmentSummaryDto>> PreviewAsync(
        int surveyId, SurveyAssignmentRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>Adds the missing assignments, owners and report dates of the periods.</summary>
    Task<Result<SurveyAssignmentSummaryDto>> AssignAsync(
        int surveyId, SurveyAssignmentRequestDto request, CancellationToken cancellationToken = default);
}
