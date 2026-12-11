using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Respondents' side of share links: what a link shows before answering, and surveys opened through signed-in links,
/// answered by the signed-in person only. A malformed token, an unknown, revoked or deleted link and an unpublished
/// survey are all NotFound.
/// </summary>
public interface IShareLinkLaunchService
{
    /// <summary>The survey's name, the link's access mode and whether it takes new responses now.</summary>
    Task<Result<ShareLinkInfoDto>> GetInfoAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a signed-in link for the person: NotFound for a public link too; Conflict when the survey has a question
    /// the link can't serve, or when the person has no response yet and the link takes no new ones.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="personId"/> is not a person (0 or less).</exception>
    Task<Result<ShareLinkLaunchDto>> OpenSignedInAsync(string token, int personId, CancellationToken cancellationToken = default);

    /// <summary>The form of the person's signed-in launch, with the answers they saved; NotFound otherwise.</summary>
    Task<Result<SurveyLaunchFormDto>> GetSignedInFormAsync(Guid launchKey, int personId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the person's answers through their signed-in launch: one response per person and survey. NotFound for
    /// another's or a run-out launch, or a revoked link; Conflict when the survey is unpublished or, for a first
    /// response, the link takes no new ones; Failure for answers that do not fit the survey.
    /// </summary>
    Task<Result<SurveyLaunchSavedDto>> SaveSignedInResponseAsync(
        Guid launchKey, int personId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default);

    /// <summary>An image of the survey opened by the person's signed-in launch; NotFound otherwise.</summary>
    Task<Result<DesignAssetFileDto>> GetSignedInAssetAsync(
        Guid launchKey, int personId, int designAssetId, CancellationToken cancellationToken = default);
}
