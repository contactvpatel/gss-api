using System.Text.Json;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Business.Services;

/// <summary>
/// Surveys opened for one respondent (launches), whatever opened them. Saves the answers into the legacy response
/// tables exactly as the old MVC page did, then tells the host through the completion outbox. A launch's context is
/// fixed when it is stored; a save takes it from there, so a request cannot point the answers at another event, person
/// or response. Knows nothing of how a launch was opened: the legacy survey entry, host launches and share links each
/// pass the access their endpoints grant. A share-link launch is used only while its link is active and its survey
/// published, and is never reported to a host: a link's application ID has no completion callback.
/// </summary>
public partial class SurveyLaunchService(
    ISurveyRenderService renderService,
    ISurveyService surveyService,
    ISurveyExternalOptionsService externalOptionsService,
    ISurveyCompletionService completionService,
    IDesignAssetService designAssetService,
    ISurveyLaunchRepository launchRepository,
    ISurveyResponseRepository responseRepository,
    ISurveyShareLinkRepository linkRepository,
    ISurveyCompletionOutboxRepository outboxRepository,
    ISurveyCallbackService callbackService,
    IUnitOfWork unitOfWork,
    IOptions<SurveyCallbackOptions> callbackOptions,
    TimeProvider timeProvider,
    ILogger<SurveyLaunchService> logger) : ISurveyLaunchService
{
    /// <summary>Launches deleted per statement by the cleanup.</summary>
    public const int CleanupBatchSize = 1000;

    private const string ReadOnlyMessage = "This survey is open in read-only mode. Changes cannot be saved.";

    private const string UnpublishedMessage = "This survey is no longer published, so answers can't be saved.";

    private const string AlreadySubmittedMessage =
        "These answers were already submitted. Open the link again to send another response.";

    private static readonly HashSet<string> TypedAnswerTypes =
        ["Text Box", "Text Area (Multiline Text Box)", "Date", "Time", "Rating Star", "Single Checkbox", "Multiple CheckBox", QuestionTypeNames.Ranking];

    /// <inheritdoc />
    public async Task<Result<SurveyLaunchFormDto>> CreateAsync(
        SurveyLaunchRecord launch, SurveyRenderDto survey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(survey);
        ArgumentException.ThrowIfNullOrWhiteSpace(launch.Source);
        var stored = await launchRepository.AddAsync(launch, cancellationToken).ConfigureAwait(false);
        return await BuildFormAsync(stored, survey, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<SurveyLaunchFormDto>> GetFormAsync(
        SurveyLaunchAccess access, Guid launchId, CancellationToken cancellationToken = default)
    {
        var launch = await GetLaunchAsync(access, launchId, cancellationToken).ConfigureAwait(false);
        // A public launch that saved its response is spent: no form is served for it. Its images stay available until it
        // expires, because the thank-you page loads them after the save.
        if (launch is null || (launch.Source == SurveyLaunchSources.PublicLink && launch.ConsumedAt is not null)
            || !await IsUsableAsync(launch, cancellationToken).ConfigureAwait(false))
        {
            return Result<SurveyLaunchFormDto>.NotFound();
        }

        var render = await renderService.GetAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        return render.IsSuccess
            ? await BuildFormAsync(launch, render.Value, cancellationToken).ConfigureAwait(false)
            : Result<SurveyLaunchFormDto>.NotFound();
    }

    /// <inheritdoc />
    public async Task<Result<SurveyLaunchSavedDto>> SaveResponseAsync(
        SurveyLaunchAccess access, Guid launchId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var launch = await GetLaunchAsync(access, launchId, cancellationToken).ConfigureAwait(false);
        if (launch is null)
        {
            return Result<SurveyLaunchSavedDto>.NotFound();
        }

        if (launch.Mode == SurveyLaunchModes.View)
        {
            return Result<SurveyLaunchSavedDto>.Failure(ReadOnlyMessage);
        }

        SurveyShareLink? link = null;
        if (IsLinkSource(launch.Source))
        {
            link = await GetLinkAsync(launch, cancellationToken).ConfigureAwait(false);
            if (link is null)
            {
                return Result<SurveyLaunchSavedDto>.NotFound();
            }
        }

        var survey = await surveyService.GetDetailAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        if (link is not null && survey is not { IsSuccess: true, Value.IsActive: true })
        {
            return Result<SurveyLaunchSavedDto>.Conflict(UnpublishedMessage);
        }

        // A public launch accepts one save; the consume inside the transaction is the guard, this only answers early
        // (after the link and publish checks, which come first).
        bool isPublic = launch.Source == SurveyLaunchSources.PublicLink;
        if (isPublic && launch.ConsumedAt is not null)
        {
            return Result<SurveyLaunchSavedDto>.Conflict(AlreadySubmittedMessage);
        }

        var render = await renderService.GetAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        if (!render.IsSuccess)
        {
            return Result<SurveyLaunchSavedDto>.NotFound();
        }

        // Questions can change after the link was made, and the open path's check is repeated here: a launch minted
        // before a blocking question was added must not save through it.
        if (link is not null && ShareLinkQuestionRules.Check(render.Value.Questions, link.AccessMode) is { Length: > 0 } blocking)
        {
            return Result<SurveyLaunchSavedDto>.Conflict(ShareLinkQuestionRules.ConflictMessage(blocking, link.AccessMode));
        }

        if (CheckAnswers(render.Value.Questions, dto.Answers) is { } problem)
        {
            return Result<SurveyLaunchSavedDto>.Failure(problem);
        }

        // A share link's response takes one of its slots and is open to anyone the link reaches: required answers and
        // "something answered" are enforced here, not only in the browser.
        if (link is not null)
        {
            if (ShareLinkAnswerRules.Check(render.Value, dto.Answers) is { } linkProblem)
            {
                return Result<SurveyLaunchSavedDto>.Failure(linkProblem);
            }
        }
        else
        {
            LogMissingRequired(launch.SurveyId, render.Value.Questions, dto.Answers);
        }

        // A public save never reads a response, so a link that is not open by its dates is refused before a
        // transaction starts; the count of a capped link is read later, under the link's lock.
        if (isPublic && link is not null)
        {
            string datesState = ShareLinkStates.Of(link, timeProvider.GetUtcNow().UtcDateTime, 0);
            if (datesState is ShareLinkStates.NotYetOpen or ShareLinkStates.Closed)
            {
                logger.NewResponseRefused(link.SurveyShareLinkId, link.SurveyId, datesState);
                return Result<SurveyLaunchSavedDto>.Conflict(ShareLinkStates.RefusalMessage(datesState));
            }
        }

        string anonymity = await AnonymityOfAsync(survey, cancellationToken).ConfigureAwait(false);
        bool anonymous = anonymity == SurveyAnonymity.Yes || (anonymity == SurveyAnonymity.Optional && dto.Anonymous);

        // A share link's application ID never has a completion callback: no host to tell, nothing worth logging, and
        // no external call that could end up inside the transaction.
        bool tellHost = link is null && launch.SurveyOccurrenceId is null && callbackService.IsConfigured(launch.ApplicationId);
        if (link is null && launch.SurveyOccurrenceId is null && !tellHost)
        {
            LogNoCallback(launch.ApplicationId);
        }

        var lookup = Lookup(launch);
        // A public response names no one: CreatedBy 0 (read as unknown) and no person, whatever the launch says.
        int author = isPublic ? 0 : launch.UserId;
        int? outboxId = null;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            DateTime now = timeProvider.GetUtcNow().UtcDateTime;
            SurveyResponseRecord? existing;
            if (launch.Source == SurveyLaunchSources.SsoLink)
            {
                // Read after the lock, so a link created meanwhile is seen.
                await responseRepository.LockResourceAsync(PersonLockName(launch), ct).ConfigureAwait(false);
                existing = await FindPersonResponseAsync(launch, ct).ConfigureAwait(false);
            }
            else if (isPublic)
            {
                // Always a new response, never looked up, so no response lock: the lock of a launch without an event
                // is one per survey, and would queue a whole crowd answering one QR code behind it.
                existing = null;
            }
            else
            {
                await responseRepository.LockAsync(lookup, ct).ConfigureAwait(false);
                existing = await FindExistingAsync(lookup, ct).ConfigureAwait(false);
            }

            // One response per public launch: the first save to mark it wins, and a rollback leaves it unused. It
            // comes before the cap lock, which then covers only the count and the inserts.
            if (isPublic && !await launchRepository.TryConsumeAsync(launch.LaunchKey, now, ct).ConfigureAwait(false))
            {
                return Result<SurveyLaunchSavedDto>.Conflict(AlreadySubmittedMessage);
            }

            // A capped link counts under its own lock (public saves too). Nothing but the response insert follows,
            // and the lock lasts until the commit: a capped link's saves run one after the other (person lock, when
            // there is one, always first).
            if (existing is null && link is not null
                && await RefuseNewResponseAsync(link, now, ct).ConfigureAwait(false) is { } refusal)
            {
                return Result<SurveyLaunchSavedDto>.Conflict(refusal);
            }

            bool created = existing is null;
            SurveyResponseRecord response;
            List<SurveyResponseAnswerRecord> answers = [];
            if (existing is null)
            {
                response = await responseRepository.AddAsync(new SurveyResponseRecord
                {
                    SurveyId = launch.SurveyId,
                    EventId = launch.EventId,
                    GeoLevelId = launch.GeoLevelId,
                    EntityId = launch.EntityId,
                    DepartmentId = launch.DepartmentId,
                    RoleId = launch.RoleId,
                    PositionId = launch.PositionId,
                    SurveyOccurrenceId = launch.SurveyOccurrenceId,
                    ApplicationId = launch.ApplicationId,
                    PersonId = anonymous || isPublic ? null : launch.PersonId,
                    PersonEntityId = launch.PersonEntityId,
                    Created = now,
                    CreatedBy = author,
                    LastUpdated = now,
                    LastUpdatedBy = author
                }, ct).ConfigureAwait(false);
                answers.AddRange(dto.Answers.Select(a => ToRecord(response.SurveyResponseId, a, 0)));
            }
            else
            {
                response = existing;
                response.PersonId = anonymous ? null : launch.PersonId;
                response.LastUpdated = now;
                response.LastUpdatedBy = launch.UserId;
                await responseRepository.UpdateAsync(response, ct).ConfigureAwait(false);
                var current = (await responseRepository.GetAnswersAsync(response.SurveyResponseId, ct).ConfigureAwait(false))
                    .GroupBy(a => a.QuestionId)
                    .ToDictionary(g => g.Key, g => g.First().SurveyResponseAnswerId);
                answers.AddRange(dto.Answers.Select(a => ToRecord(response.SurveyResponseId, a, current.GetValueOrDefault(a.QuestionId))));
            }

            await responseRepository.SaveAnswersAsync(answers, author, now, ct).ConfigureAwait(false);

            if (tellHost)
            {
                var message = await outboxRepository.AddAsync(new SurveyCompletionMessage
                {
                    SurveyResponseId = response.SurveyResponseId,
                    ApplicationId = launch.ApplicationId,
                    PayloadJson = SurveyCompletionPayload.Build(
                        launch.EventId,
                        launch.PersonId,
                        launch.SurveyId,
                        anonymous ? null : response.SurveyResponseId,
                        now,
                        launch.UserId),
                    NextAttemptAt = now,
                    Created = now
                }, ct).ConfigureAwait(false);
                outboxId = message.SurveyCompletionOutboxId;
            }

            return Result<SurveyLaunchSavedDto>.Success(new SurveyLaunchSavedDto
            {
                SurveyResponseId = response.SurveyResponseId,
                Created = created,
                Saved = now,
                Completion = tellHost ? SurveyCompletionStates.Pending : SurveyCompletionStates.None
            });
        }, logger, cancellationToken).ConfigureAwait(false);

        if (!saved.IsSuccess)
        {
            return saved;
        }

        LogSaved(saved.Value.SurveyResponseId, launch.SurveyId, saved.Value.Created, dto.Answers.Count);
        if (outboxId is not { } id)
        {
            return saved;
        }

        // The old app told the host before showing its result page; try once now so the host shows Completed when
        // the dialog closes, and leave failures to the outbox.
        bool delivered = await completionService
            .TryDeliverAsync(id, callbackOptions.Value.InlineTimeout, cancellationToken).ConfigureAwait(false);
        return Result<SurveyLaunchSavedDto>.Success(saved.Value with
        {
            Completion = delivered ? SurveyCompletionStates.Delivered : SurveyCompletionStates.Pending
        });
    }

    /// <inheritdoc />
    public async Task<Result<DesignAssetFileDto>> GetAssetAsync(
        SurveyLaunchAccess access, Guid launchId, int designAssetId, CancellationToken cancellationToken = default)
    {
        var launch = await GetLaunchAsync(access, launchId, cancellationToken).ConfigureAwait(false);
        if (launch is null || !await IsUsableAsync(launch, cancellationToken).ConfigureAwait(false))
        {
            return Result<DesignAssetFileDto>.NotFound();
        }

        var survey = await surveyService.GetDetailAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        return survey.IsSuccess
            ? await designAssetService.GetFileAsync(designAssetId, [survey.Value.DepartmentId], cancellationToken).ConfigureAwait(false)
            : Result<DesignAssetFileDto>.NotFound();
    }

    /// <inheritdoc />
    public async Task<int> DeleteExpiredLaunchesAsync(CancellationToken cancellationToken = default)
    {
        DateTime before = timeProvider.GetUtcNow().UtcDateTime;
        int total = 0;
        int deleted;
        do
        {
            deleted = await launchRepository.DeleteExpiredAsync(before, CleanupBatchSize, cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted == CleanupBatchSize);

        return total;
    }

    /// <summary>An active launch the access allows; null when it ran out, never existed or is not the caller's.</summary>
    private async Task<SurveyLaunchRecord?> GetLaunchAsync(SurveyLaunchAccess access, Guid launchId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        if (launchId == Guid.Empty)
        {
            return null;
        }

        var launch = await launchRepository.GetActiveAsync(launchId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);
        if (launch is null || !access.Allows(launch))
        {
            return null;
        }

        // A signed-in link's response is found by its CreatedBy; public ones have 0, so a launch must name a person.
        return launch.Source == SurveyLaunchSources.SsoLink && launch.UserId <= 0 ? null : launch;
    }

    private static bool IsLinkSource(string source)
    {
        return source is SurveyLaunchSources.SsoLink or SurveyLaunchSources.PublicLink;
    }

    /// <summary>
    /// The active link a share-link launch was opened through, when it still serves the launch's mode; null otherwise
    /// (revoked, deleted, or another mode).
    /// </summary>
    private async Task<SurveyShareLink?> GetLinkAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken)
    {
        string mode = launch.Source == SurveyLaunchSources.SsoLink ? ShareLinkAccessModes.Sso : ShareLinkAccessModes.Public;
        var link = await linkRepository.GetByApplicationIdAsync(launch.ApplicationId, cancellationToken).ConfigureAwait(false);
        return link is { IsActive: true } && link.SurveyId == launch.SurveyId && link.AccessMode == mode ? link : null;
    }

    /// <summary>
    /// Whether the launch may still be used: always for other sources; for a share link, while the link is active and
    /// its survey published (the render read also draws drafts, so it does not check that).
    /// </summary>
    private async Task<bool> IsUsableAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken)
    {
        if (!IsLinkSource(launch.Source))
        {
            return true;
        }

        if (await GetLinkAsync(launch, cancellationToken).ConfigureAwait(false) is null)
        {
            return false;
        }

        var survey = await surveyService.GetDetailAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        return survey is { IsSuccess: true, Value.IsActive: true };
    }

    /// <summary>
    /// Why the link takes no new response now, or null when it does. A capped link counts under its own lock
    /// (<c>share-link-cap:{linkId}</c>), so two first saves cannot both take its last place; an uncapped link takes no
    /// lock at all.
    /// </summary>
    private async Task<string?> RefuseNewResponseAsync(SurveyShareLink link, DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (link.MaxResponses is not null)
        {
            await responseRepository.LockResourceAsync(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"share-link-cap:{link.SurveyShareLinkId}"),
                cancellationToken).ConfigureAwait(false);
        }

        string state = await ShareLinkStates.ReadAsync(link, responseRepository, nowUtc, cancellationToken).ConfigureAwait(false);
        if (state == ShareLinkStates.Open)
        {
            return null;
        }

        logger.NewResponseRefused(link.SurveyShareLinkId, link.SurveyId, state);
        return ShareLinkStates.RefusalMessage(state);
    }

    /// <summary>Saves of one person's signed-in response to one survey run one after the other.</summary>
    private static string PersonLockName(SurveyLaunchRecord launch)
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"share-link-response:{launch.SurveyId}:{launch.UserId}");
    }

    private async Task<Result<SurveyLaunchFormDto>> BuildFormAsync(
        SurveyLaunchRecord launch, SurveyRenderDto survey, CancellationToken cancellationToken)
    {
        var existing = await FindShownAsync(launch, cancellationToken).ConfigureAwait(false);
        var saved = existing is null
            ? []
            : await responseRepository.GetAnswersAsync(existing.SurveyResponseId, cancellationToken).ConfigureAwait(false);
        Dictionary<int, SurveyLaunchAnswerDto> answers = [];
        foreach (var answer in saved)
        {
            answers.TryAdd(answer.QuestionId, new SurveyLaunchAnswerDto
            {
                QuestionId = answer.QuestionId,
                ResponseId = answer.ResponseId,
                Value = answer.Value
            });
        }

        // The old page put prefilled text over saved text.
        foreach ((int questionId, string text) in ReadPrefill(launch.PrefillJson))
        {
            answers[questionId] = new SurveyLaunchAnswerDto { QuestionId = questionId, Value = text };
        }

        var external = await externalOptionsService.GetAsync(survey.Questions, launch.PositionId, cancellationToken).ConfigureAwait(false);
        string anonymity = await GetAnonymityAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        return Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto
        {
            LaunchId = launch.LaunchKey,
            ExpiresAt = launch.ExpiresAt,
            Mode = launch.Mode,
            HostTheme = launch.HostTheme,
            Anonymity = anonymity,
            SurveyResponseId = existing?.SurveyResponseId,
            Survey = survey,
            Answers = [.. answers.Values.OrderBy(a => a.QuestionId)],
            ExternalOptions = external
        });
    }

    /// <summary>The survey's anonymity by its code's name, as the old page knew it.</summary>
    private async Task<string> GetAnonymityAsync(int surveyId, CancellationToken cancellationToken)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return await AnonymityOfAsync(survey, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The anonymity of a survey already read; <see cref="SurveyAnonymity.No"/> when it was not found.</summary>
    private async Task<string> AnonymityOfAsync(Result<SurveyDto> survey, CancellationToken cancellationToken)
    {
        if (!survey.IsSuccess)
        {
            return SurveyAnonymity.No;
        }

        var lookups = await surveyService.GetLookupsAsync(cancellationToken).ConfigureAwait(false);
        return SurveyAnonymity.FromCodeName(lookups.AnonymousTypes.FirstOrDefault(t => t.CodeId == survey.Value.SurveyAnonymousTypeId)?.Name);
    }

    private static Dictionary<int, string> ReadPrefill(string? prefillJson)
    {
        return string.IsNullOrWhiteSpace(prefillJson)
            ? []
            : JsonSerializer.Deserialize<Dictionary<int, string>>(prefillJson) ?? [];
    }

    /// <summary>Why the answers do not fit the survey, or null when they do.</summary>
    private static string? CheckAnswers(IReadOnlyList<SurveyQuestionDto> questions, IReadOnlyList<SurveyLaunchAnswerDto> answers)
    {
        var byId = questions.GroupBy(q => q.QuestionId).ToDictionary(g => g.Key, g => g.First());
        foreach (var answer in answers)
        {
            if (!byId.TryGetValue(answer.QuestionId, out var question))
            {
                return $"Question {answer.QuestionId} is not in this survey.";
            }

            if (answer.ResponseId is { } responseId
                && !SurveyExternalOptionsService.IsExternal(question.QuestionTypeName)
                && !TypedAnswerTypes.Contains(question.QuestionTypeName)
                && question.Responses.All(r => r.ResponseId != responseId))
            {
                return $"Option {responseId} is not a choice of question {answer.QuestionId}.";
            }

            if (SurveyAnswerPatterns.Check(question, answer.Value) is { } message)
            {
                return $"Question {answer.QuestionId}: {message}";
            }

            if (SurveyAnswerFormats.Check(question, answer.Value) is { } formatMessage)
            {
                return $"Question {answer.QuestionId}: {formatMessage}";
            }
        }

        return null;
    }

    /// <summary>
    /// The response the launch shows and updates: only one its own values name (an event or an occurrence), never the
    /// first response anyone gave the survey.
    /// </summary>
    private async Task<SurveyResponseRecord?> FindExistingAsync(SurveyResponseLookup lookup, CancellationToken cancellationToken)
    {
        return lookup.NamesAResponse
            ? await responseRepository.FindAsync(lookup, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>
    /// The response the launch's form shows: for a signed-in link, the person's response through any of the survey's
    /// signed-in links; otherwise the one its own values name. A public link's launch never shows one.
    /// </summary>
    private async Task<SurveyResponseRecord?> FindShownAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken)
    {
        if (launch.Source != SurveyLaunchSources.SsoLink)
        {
            return await FindExistingAsync(Lookup(launch), cancellationToken).ConfigureAwait(false);
        }

        return await FindPersonResponseAsync(launch, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A signed-in person's one response to the survey: through every signed-in link it ever had (revoked and deleted
    /// ones too).
    /// </summary>
    private async Task<SurveyResponseRecord?> FindPersonResponseAsync(SurveyLaunchRecord launch, CancellationToken cancellationToken)
    {
        var applicationIds = await linkRepository.GetSsoApplicationIdsAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        return await responseRepository.FindLinkResponseAsync(launch.SurveyId, applicationIds, launch.UserId, cancellationToken)
            .ConfigureAwait(false);
    }

    private static SurveyResponseLookup Lookup(SurveyLaunchRecord launch)
    {
        return new SurveyResponseLookup(launch.SurveyId, launch.ApplicationId, launch.EventId, launch.SurveyOccurrenceId, launch.PersonId);
    }

    private static SurveyResponseAnswerRecord ToRecord(int surveyResponseId, SurveyLaunchAnswerDto answer, int surveyResponseAnswerId)
    {
        return new SurveyResponseAnswerRecord
        {
            SurveyResponseAnswerId = surveyResponseAnswerId,
            SurveyResponseId = surveyResponseId,
            QuestionId = answer.QuestionId,
            ResponseId = answer.ResponseId,
            Value = answer.Value
        };
    }

    /// <summary>Q5: the old page checked required answers only in the browser; log what the server would refuse.</summary>
    private void LogMissingRequired(int surveyId, IReadOnlyList<SurveyQuestionDto> questions, IReadOnlyList<SurveyLaunchAnswerDto> answers)
    {
        var answered = answers
            .Where(a => a.ResponseId is not null || !string.IsNullOrWhiteSpace(a.Value))
            .Select(a => a.QuestionId)
            .ToHashSet();
        int missing = questions.Count(q => q.IsMandatory && !answered.Contains(q.QuestionId));
        if (missing > 0)
        {
            LogRequiredUnanswered(surveyId, missing);
        }
    }

    [LoggerMessage(EventId = 3213, Level = LogLevel.Information,
        Message = "Survey response {SurveyResponseId} of survey {SurveyId} saved (created: {Created}) with {Count} answers")]
    private partial void LogSaved(int surveyResponseId, int surveyId, bool created, int count);

    [LoggerMessage(EventId = 3214, Level = LogLevel.Information,
        Message = "Survey {SurveyId} saved with {Count} required questions unanswered (checked in the browser only)")]
    private partial void LogRequiredUnanswered(int surveyId, int count);

    [LoggerMessage(EventId = 3215, Level = LogLevel.Information,
        Message = "No survey callback is configured for application {ApplicationId}; the host is not told")]
    private partial void LogNoCallback(Guid applicationId);
}
