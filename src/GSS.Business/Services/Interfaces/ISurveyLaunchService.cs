using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Surveys opened for one respondent (launches), whatever opened them: the stored context says who answers and for
/// what, and every save takes it from there. The legacy survey entry opens launches from old EMS/ERS links; host
/// launches will open them app to app. Each caller passes the access its endpoints grant.
/// </summary>
public interface ISurveyLaunchService
{
    /// <summary>Stores a new launch and returns its form: the survey, the answers saved before and the MIS choices.</summary>
    Task<Result<SurveyLaunchFormDto>> CreateAsync(SurveyLaunchRecord launch, SurveyRenderDto survey, CancellationToken cancellationToken = default);

    /// <summary>The form of an active launch the access allows; NotFound otherwise.</summary>
    Task<Result<SurveyLaunchFormDto>> GetFormAsync(SurveyLaunchAccess access, Guid launchId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the answers with the launch's context, creating the response or updating the one the launch finds, and
    /// tells the host application. NotFound for a launch the access does not allow; Failure for a view-only launch or
    /// answers that do not belong to the survey.
    /// </summary>
    Task<Result<SurveyLaunchSavedDto>> SaveResponseAsync(
        SurveyLaunchAccess access, Guid launchId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default);

    /// <summary>An image of the launched survey's department; NotFound otherwise.</summary>
    Task<Result<DesignAssetFileDto>> GetAssetAsync(
        SurveyLaunchAccess access, Guid launchId, int designAssetId, CancellationToken cancellationToken = default);

    /// <summary>Deletes launches that ran out, in batches; returns how many.</summary>
    Task<int> DeleteExpiredLaunchesAsync(CancellationToken cancellationToken = default);
}
