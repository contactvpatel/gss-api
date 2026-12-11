using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// Respondents' side of share links. A token is found only through the SHA-256 of its bytes, and every call checks,
/// in order: the link exists and is active, the survey is published, the link's mode suits the route. Signed-in links
/// open a launch for the signed-in person; answering it goes through <see cref="ISurveyLaunchService"/> with access to
/// that person's signed-in launches only, which keeps one response per person and survey.
/// </summary>
public class ShareLinkLaunchService(
    ISurveyShareLinkRepository linkRepository,
    ISurveyRepository surveyRepository,
    ISurveyResponseRepository responseRepository,
    ISurveyRenderService renderService,
    ISurveyLaunchService launchService,
    IOptions<ShareLinkOptions> options,
    TimeProvider timeProvider,
    ILogger<ShareLinkLaunchService> logger) : IShareLinkLaunchService
{
    /// <inheritdoc />
    public async Task<Result<ShareLinkInfoDto>> GetInfoAsync(string token, CancellationToken cancellationToken = default)
    {
        var (link, survey) = await FindAsync(token, cancellationToken).ConfigureAwait(false);
        if (link is null || survey is null)
        {
            return Result<ShareLinkInfoDto>.NotFound();
        }

        string state = await ShareLinkStates.ReadAsync(link, responseRepository, timeProvider.GetUtcNow().UtcDateTime, cancellationToken)
            .ConfigureAwait(false);
        return Result<ShareLinkInfoDto>.Success(new ShareLinkInfoDto
        {
            SurveyName = survey.Name,
            AccessMode = link.AccessMode,
            State = state,
            // Public links get their CAPTCHA site key with the public launch routes.
            CaptchaSiteKey = null
        });
    }

    /// <inheritdoc />
    public async Task<Result<ShareLinkLaunchDto>> OpenSignedInAsync(string token, int personId, CancellationToken cancellationToken = default)
    {
        // Public responses are stored with CreatedBy 0, so a person must be a real ID or the lookup would find them.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        var (link, survey) = await FindAsync(token, cancellationToken).ConfigureAwait(false);
        if (link is null || survey is null || link.AccessMode != ShareLinkAccessModes.Sso)
        {
            return Result<ShareLinkLaunchDto>.NotFound();
        }

        // The render read draws drafts too (Preview); the published check above is this service's own.
        var render = await renderService.GetAsync(link.SurveyId, cancellationToken).ConfigureAwait(false);
        if (!render.IsSuccess)
        {
            return Result<ShareLinkLaunchDto>.NotFound();
        }

        // Questions can change after the link was made, so the check made at creation is repeated.
        string[] blocking = ShareLinkQuestionRules.Check(render.Value.Questions, link.AccessMode);
        if (blocking.Length > 0)
        {
            return Result<ShareLinkLaunchDto>.Conflict(
                $"This survey can't be answered through this link: these questions need the respondent's position: {string.Join(", ", blocking)}.");
        }

        var applicationIds = await linkRepository.GetSsoApplicationIdsAsync(link.SurveyId, cancellationToken).ConfigureAwait(false);
        var existing = await responseRepository.FindLinkResponseAsync(link.SurveyId, applicationIds, personId, cancellationToken)
            .ConfigureAwait(false);
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        if (existing is null)
        {
            // Dates and cap stop new responses only: a person who answered may still change the answers.
            string state = await ShareLinkStates.ReadAsync(link, responseRepository, now, cancellationToken).ConfigureAwait(false);
            if (state != ShareLinkStates.Open)
            {
                logger.NewResponseRefused(link.SurveyShareLinkId, link.SurveyId, state);
                return Result<ShareLinkLaunchDto>.Conflict(ShareLinkStates.RefusalMessage(state));
            }
        }

        var launch = new SurveyLaunchRecord
        {
            LaunchKey = Guid.NewGuid(),
            Source = SurveyLaunchSources.SsoLink,
            SurveyId = link.SurveyId,
            ApplicationId = link.ApplicationId,
            UserId = personId,
            PersonId = personId,
            Mode = SurveyLaunchModes.Respond,
            Created = now,
            ExpiresAt = now + options.Value.SignedInLaunchLifetime
        };

        var form = await launchService.CreateAsync(launch, render.Value, cancellationToken).ConfigureAwait(false);
        if (!form.IsSuccess)
        {
            return Result<ShareLinkLaunchDto>.NotFound();
        }

        logger.Opened(link.SurveyShareLinkId, link.SurveyId, launch.LaunchKey, existing is not null);
        return Result<ShareLinkLaunchDto>.Success(new ShareLinkLaunchDto
        {
            LaunchKey = launch.LaunchKey,
            ExpiresAt = launch.ExpiresAt,
            HasResponse = existing is not null
        });
    }

    /// <inheritdoc />
    public Task<Result<SurveyLaunchFormDto>> GetSignedInFormAsync(Guid launchKey, int personId, CancellationToken cancellationToken = default)
    {
        return launchService.GetFormAsync(SignedIn(personId), launchKey, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<SurveyLaunchSavedDto>> SaveSignedInResponseAsync(
        Guid launchKey, int personId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default)
    {
        return launchService.SaveResponseAsync(SignedIn(personId), launchKey, dto, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<DesignAssetFileDto>> GetSignedInAssetAsync(
        Guid launchKey, int personId, int designAssetId, CancellationToken cancellationToken = default)
    {
        return launchService.GetAssetAsync(SignedIn(personId), launchKey, designAssetId, cancellationToken);
    }

    /// <summary>Only the person's own signed-in launches.</summary>
    private static SurveyLaunchAccess SignedIn(int personId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        return new SurveyLaunchAccess(SurveyLaunchSources.SsoLink, personId);
    }

    /// <summary>The active link the token names and its published survey; nulls otherwise, without a query for a malformed token.</summary>
    private async Task<(SurveyShareLink? Link, Survey? Survey)> FindAsync(string token, CancellationToken cancellationToken)
    {
        if (!ShareLinkTokens.TryParse(token, out byte[] raw))
        {
            return (null, null);
        }

        var link = await linkRepository.GetByTokenHashAsync(ShareLinkTokens.Hash(raw), cancellationToken).ConfigureAwait(false);
        if (link is not { IsActive: true })
        {
            return (null, null);
        }

        var survey = await surveyRepository.GetByIdAsync(link.SurveyId, cancellationToken).ConfigureAwait(false);
        return survey is { IsActive: true } ? (link, survey) : (null, null);
    }
}
