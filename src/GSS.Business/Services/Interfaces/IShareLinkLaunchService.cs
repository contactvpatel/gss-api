using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Respondents' side of share links: what a link shows before answering; surveys opened through signed-in links,
/// answered by the signed-in person only; and surveys opened through public links after a CAPTCHA, each opening
/// answered once. A malformed token, an unknown, revoked or deleted link and an unpublished survey are all NotFound,
/// and a launch is served only through the routes of its own source.
/// </summary>
public interface IShareLinkLaunchService
{
    /// <summary>
    /// The survey's name, the link's access mode, whether it takes new responses now and, for a public link, the
    /// CAPTCHA site key.
    /// </summary>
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

    /// <summary>
    /// Opens a public link for anyone, after the CAPTCHA: NotFound for a signed-in link too; Conflict when the survey has
    /// a question a public link can't serve or the link takes no new responses now (the CAPTCHA is not asked then);
    /// Failure when the provider refuses the token. Nothing runs in a transaction, so the provider is called before any.
    /// </summary>
    /// <exception cref="GSS.Core.Exceptions.ExternalServiceException">The CAPTCHA provider gave no verdict (fails closed, 503).</exception>
    Task<Result<ShareLinkLaunchDto>> OpenPublicAsync(
        string token, string captchaToken, string? clientIp, CancellationToken cancellationToken = default);

    /// <summary>The form of a public launch (no answers: each opening is a new response); NotFound otherwise.</summary>
    Task<Result<SurveyLaunchFormDto>> GetPublicFormAsync(Guid launchKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the one response of a public launch: NotFound for a run-out or signed-in launch, or a revoked or deleted
    /// link; Conflict when the launch already saved its response, the survey is unpublished, or the link takes no new
    /// responses; Failure for answers that do not fit the survey.
    /// </summary>
    Task<Result<SurveyLaunchSavedDto>> SavePublicResponseAsync(
        Guid launchKey, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default);

    /// <summary>An image of the survey a public launch opened; NotFound otherwise.</summary>
    Task<Result<DesignAssetFileDto>> GetPublicAssetAsync(Guid launchKey, int designAssetId, CancellationToken cancellationToken = default);
}
