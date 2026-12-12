using System.Security.Cryptography;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// Managers' side of share links. A link stores the SHA-256 of its token (for lookup) and the token encrypted (to show
/// the address again); the plain token exists only in memory and in the response. The cipher is bound to the link's ID,
/// so it is written right after the insert, in the same transaction.
/// </summary>
public class SurveyShareLinkService(
    ISurveyRepository surveyRepository,
    ISurveyQuestionService surveyQuestionService,
    ISurveyShareLinkRepository linkRepository,
    ISurveyResponseRepository responseRepository,
    IShareLinkTokenProtector tokenProtector,
    IOptions<ShareLinkOptions> options,
    IUnitOfWork unitOfWork,
    ILogger<SurveyShareLinkService> logger)
    : ISurveyShareLinkService
{
    // The cipher column is NOT NULL: the insert carries a cipher-sized placeholder that the same transaction replaces.
    private static readonly byte[] PlaceholderCipher = new byte[12 + ShareLinkTokens.RawLength + 16];

    private const string NotPublished = "Publish the survey before sharing it.";
    private const string DatesOutOfOrder = "Closes at must be later than opens at.";

    /// <inheritdoc />
    public async Task<Result<SurveyShareLinkDto>> CreateAsync(
        int surveyId, CreateSurveyShareLinkDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyShareLinkDto>.NotFound();
        }

        if (dto.AccessMode is not (ShareLinkAccessModes.Sso or ShareLinkAccessModes.Public))
        {
            return Result<SurveyShareLinkDto>.Failure("Access mode must be Sso or Public.");
        }

        if (!survey.IsActive)
        {
            return Result<SurveyShareLinkDto>.Conflict(NotPublished);
        }

        if (!DatesInOrder(dto.OpensAt, dto.ClosesAt))
        {
            return Result<SurveyShareLinkDto>.Failure(DatesOutOfOrder);
        }

        var questions = await surveyQuestionService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!questions.IsSuccess)
        {
            return Result<SurveyShareLinkDto>.NotFound();
        }

        string[] blocking = ShareLinkQuestionRules.Check(questions.Value, dto.AccessMode);
        if (blocking.Length > 0)
        {
            return Result<SurveyShareLinkDto>.Conflict(ShareLinkQuestionRules.ConflictMessage(blocking, dto.AccessMode));
        }

        byte[] raw = RandomNumberGenerator.GetBytes(ShareLinkTokens.RawLength);
        var link = new SurveyShareLink
        {
            SurveyId = surveyId,
            ApplicationId = Guid.NewGuid(),
            TokenHash = ShareLinkTokens.Hash(raw),
            TokenCipher = PlaceholderCipher,
            AccessMode = dto.AccessMode,
            Label = dto.Label,
            OpensAt = dto.OpensAt,
            ClosesAt = dto.ClosesAt,
            MaxResponses = dto.MaxResponses,
            IsActive = true
        };

        await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await linkRepository.AddAsync(link, ct).ConfigureAwait(false);
                var (cipher, keyVersion) = tokenProtector.Protect(link.SurveyShareLinkId, raw);
                await linkRepository.UpdateTokenCipherAsync(link.SurveyShareLinkId, link.TokenKeyVersion, cipher, keyVersion, ct).ConfigureAwait(false);
                link.TokenCipher = cipher;
                link.TokenKeyVersion = keyVersion;
            },
            logger,
            cancellationToken).ConfigureAwait(false);

        logger.Created(link.SurveyShareLinkId, surveyId, link.AccessMode);
        // No URL: the idempotency store keeps this response for 24 hours, and the token must never be stored in plain text.
        // Managers read the address from the list.
        return Result<SurveyShareLinkDto>.Success(ToDto(link, 0, includeUrl: false));
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyShareLinkDto>>> ListAsync(
        int surveyId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<IReadOnlyList<SurveyShareLinkDto>>.NotFound();
        }

        var links = await linkRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (links.Count == 0)
        {
            return Result<IReadOnlyList<SurveyShareLinkDto>>.Success([]);
        }

        var counts = await responseRepository
            .CountByApplicationIdsAsync(surveyId, [.. links.Select(l => l.ApplicationId)], cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<SurveyShareLinkDto>>.Success(
            [.. links.Select(l => ToDto(l, counts.GetValueOrDefault(l.ApplicationId)))]);
    }

    /// <inheritdoc />
    public async Task<Result<SurveyShareLinkDto>> UpdateAsync(
        int surveyId, int linkId, UpdateSurveyShareLinkDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var link = await FindAsync(surveyId, linkId, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return Result<SurveyShareLinkDto>.NotFound();
        }

        // A full replacement: a null date or limit clears the stored value.
        if (!DatesInOrder(dto.OpensAt, dto.ClosesAt))
        {
            return Result<SurveyShareLinkDto>.Failure(DatesOutOfOrder);
        }

        link.Label = dto.Label;
        link.OpensAt = dto.OpensAt;
        link.ClosesAt = dto.ClosesAt;
        link.MaxResponses = dto.MaxResponses;
        link.IsActive = dto.IsActive!.Value;
        if (!await linkRepository.UpdateAsync(link, cancellationToken).ConfigureAwait(false))
        {
            return Result<SurveyShareLinkDto>.NotFound();
        }

        logger.Updated(linkId, surveyId);
        var counts = await responseRepository
            .CountByApplicationIdsAsync(surveyId, [link.ApplicationId], cancellationToken)
            .ConfigureAwait(false);
        return Result<SurveyShareLinkDto>.Success(ToDto(link, counts.GetValueOrDefault(link.ApplicationId)));
    }

    /// <inheritdoc />
    public async Task<Result<int>> DeleteAsync(int surveyId, int linkId, CancellationToken cancellationToken = default)
    {
        var link = await FindAsync(surveyId, linkId, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return Result<int>.NotFound();
        }

        await linkRepository.DeleteAsync(link, cancellationToken).ConfigureAwait(false);
        logger.Deleted(linkId, surveyId);
        return Result<int>.Success(linkId);
    }

    private static bool DatesInOrder(DateTime? opensAt, DateTime? closesAt)
    {
        return opensAt is null || closesAt is null || closesAt > opensAt;
    }

    private async Task<SurveyShareLink?> FindAsync(int surveyId, int linkId, CancellationToken cancellationToken)
    {
        var link = await linkRepository.GetByIdAsync(linkId, cancellationToken).ConfigureAwait(false);
        return link is not null && link.SurveyId == surveyId ? link : null;
    }

    private SurveyShareLinkDto ToDto(SurveyShareLink link, int responseCount, bool includeUrl = true)
    {
        string? token = includeUrl ? tokenProtector.Reveal(link.SurveyShareLinkId, link.TokenCipher, link.TokenKeyVersion) : null;
        if (includeUrl && token is null)
        {
            logger.UrlUnavailable(link.SurveyShareLinkId, link.TokenKeyVersion);
        }

        return new SurveyShareLinkDto
        {
            ShareLinkId = link.SurveyShareLinkId,
            AccessMode = link.AccessMode,
            Label = link.Label,
            Url = token is null || string.IsNullOrWhiteSpace(options.Value.UiBaseUrl)
                ? null
                : $"{options.Value.UiBaseUrl.TrimEnd('/')}/f/{token}",
            OpensAt = link.OpensAt,
            ClosesAt = link.ClosesAt,
            MaxResponses = link.MaxResponses,
            ResponseCount = responseCount,
            IsActive = link.IsActive
        };
    }
}
