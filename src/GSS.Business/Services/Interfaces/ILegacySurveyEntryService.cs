using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The legacy survey entry: surveys opened from old EMS/ERS survey links and answered without sign-in, as the old MVC
/// page was. The link says who answers and for what. Every call is NotFound while the entry is switched off
/// (<c>LegacySurveyEntry:Enabled</c>). Deleted when the hosts have moved to host launches.
/// </summary>
public interface ILegacySurveyEntryService
{
    /// <summary>
    /// Opens the survey from an old link's query: stores a launch with the link's context and returns the form.
    /// NotFound when the survey does not exist; Failure when the link cannot be read.
    /// </summary>
    Task<Result<SurveyLaunchFormDto>> OpenAsync(CreateLegacySurveyLaunchDto dto, CancellationToken cancellationToken = default);

    /// <summary>The form of a launch the entry opened; NotFound when it ran out or never existed.</summary>
    Task<Result<SurveyLaunchFormDto>> GetFormAsync(Guid launchId, CancellationToken cancellationToken = default);

    /// <summary>Saves the answers of a launch the entry opened.</summary>
    Task<Result<SurveyLaunchSavedDto>> SaveResponseAsync(
        Guid launchId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default);

    /// <summary>An image of the design of a survey the entry opened.</summary>
    Task<Result<DesignAssetFileDto>> GetAssetAsync(Guid launchId, int designAssetId, CancellationToken cancellationToken = default);
}
