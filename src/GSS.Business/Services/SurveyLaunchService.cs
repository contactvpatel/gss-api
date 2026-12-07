using System.Text.Json;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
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
/// or response. Knows nothing of how a launch was opened: the legacy survey entry and host launches each pass the
/// access their endpoints grant.
/// </summary>
public partial class SurveyLaunchService(
    ISurveyRenderService renderService,
    ISurveyService surveyService,
    ISurveyExternalOptionsService externalOptionsService,
    ISurveyCompletionService completionService,
    IDesignAssetService designAssetService,
    ISurveyLaunchRepository launchRepository,
    ISurveyResponseRepository responseRepository,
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
        if (launch is null)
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

        var render = await renderService.GetAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        if (!render.IsSuccess)
        {
            return Result<SurveyLaunchSavedDto>.NotFound();
        }

        if (CheckAnswers(render.Value.Questions, dto.Answers) is { } problem)
        {
            return Result<SurveyLaunchSavedDto>.Failure(problem);
        }

        LogMissingRequired(launch.SurveyId, render.Value.Questions, dto.Answers);
        string anonymity = await GetAnonymityAsync(launch.SurveyId, cancellationToken).ConfigureAwait(false);
        bool anonymous = anonymity == SurveyAnonymity.Yes || (anonymity == SurveyAnonymity.Optional && dto.Anonymous);
        bool tellHost = launch.SurveyOccurrenceId is null && callbackService.IsConfigured(launch.ApplicationId);
        if (launch.SurveyOccurrenceId is null && !tellHost)
        {
            LogNoCallback(launch.ApplicationId);
        }

        var lookup = Lookup(launch);
        int? outboxId = null;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            DateTime now = timeProvider.GetUtcNow().UtcDateTime;
            await responseRepository.LockAsync(lookup, ct).ConfigureAwait(false);
            var existing = await FindExistingAsync(lookup, ct).ConfigureAwait(false);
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
                    PersonId = anonymous ? null : launch.PersonId,
                    PersonEntityId = launch.PersonEntityId,
                    Created = now,
                    CreatedBy = launch.UserId,
                    LastUpdated = now,
                    LastUpdatedBy = launch.UserId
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

            await responseRepository.SaveAnswersAsync(answers, launch.UserId, now, ct).ConfigureAwait(false);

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
        if (launch is null)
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
        return launch is not null && access.Allows(launch) ? launch : null;
    }

    private async Task<Result<SurveyLaunchFormDto>> BuildFormAsync(
        SurveyLaunchRecord launch, SurveyRenderDto survey, CancellationToken cancellationToken)
    {
        var existing = await FindExistingAsync(Lookup(launch), cancellationToken).ConfigureAwait(false);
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
        if (!survey.IsSuccess)
        {
            return SurveyAnonymity.No;
        }

        var lookups = await surveyService.GetLookupsAsync(cancellationToken).ConfigureAwait(false);
        string? name = lookups.AnonymousTypes.FirstOrDefault(t => t.CodeId == survey.Value.SurveyAnonymousTypeId)?.Name?.Trim();
        return name switch
        {
            _ when string.Equals(name, SurveyAnonymity.Yes, StringComparison.OrdinalIgnoreCase) => SurveyAnonymity.Yes,
            _ when string.Equals(name, SurveyAnonymity.Optional, StringComparison.OrdinalIgnoreCase) => SurveyAnonymity.Optional,
            _ => SurveyAnonymity.No
        };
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
