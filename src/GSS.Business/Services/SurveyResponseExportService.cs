using System.Globalization;
using System.Text;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using Microsoft.Extensions.Logging;
using CoreMisService = GSS.Core.Interfaces.Services.IMisService;

namespace GSS.Business.Services;

/// <summary>
/// Builds response exports (<see cref="SurveyExportValues"/>) and keeps the callers' background exports. A file is built
/// in memory, a batch of <see cref="BatchSize"/> responses at a time: their answers, then the names they need (options
/// from <c>dbo.Response</c>, organizations from <c>dbo.MisEntity</c>, people from MIS, each looked up once). MIS
/// failing fails the export: a file never leaves names out. Background exports are claimed by a conditional update,
/// so two pods never build one, and tried <see cref="MaxAttempts"/> times.
/// </summary>
public sealed partial class SurveyResponseExportService(
    ISurveyService surveyService,
    ISurveyQuestionService questionService,
    ISurveyResponseExportRepository exportRepository,
    ISurveyResponseBrowseRepository browseRepository,
    CoreMisService misService,
    ITableFileWriterFactory writerFactory,
    IUserContext userContext,
    TimeProvider timeProvider,
    ILogger<SurveyResponseExportService> logger) : ISurveyResponseExportService
{
    /// <summary>Responses read and written per batch.</summary>
    public const int BatchSize = 500;

    /// <summary>Times a background export is started before it fails for good.</summary>
    public const int MaxAttempts = 3;

    /// <summary>How long a pod holds an export it builds; after that another pod may take it.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    /// <summary>The wait before a failed export is tried again.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>How long an export and its file are kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private const int DueBatch = 5;
    private const int DeleteBatch = 500;
    private const int MaxFileNameStem = 100;

    /// <inheritdoc />
    public async Task<Result<SurveyExportFileDto>> ExportNowAsync(int surveyId, string format, CancellationToken cancellationToken = default)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return Result<SurveyExportFileDto>.NotFound();
        }

        int count = await exportRepository.CountResponsesAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (count > ISurveyResponseExportService.DownloadNowLimit)
        {
            return Result<SurveyExportFileDto>.Conflict(string.Create(CultureInfo.InvariantCulture,
                $"The survey has more than {ISurveyResponseExportService.DownloadNowLimit:N0} responses; prepare the export in the background."));
        }

        var built = await BuildAsync(survey.Value, format, cancellationToken).ConfigureAwait(false);
        if (built is null)
        {
            return Result<SurveyExportFileDto>.NotFound();
        }

        LogExported(surveyId, format, built.Value.Count, CallerId());
        return Result<SurveyExportFileDto>.Success(ToDto(built.Value.File));
    }

    /// <inheritdoc />
    public async Task<Result<SurveyExportsDto>> ListAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return Result<SurveyExportsDto>.NotFound();
        }

        int count = await exportRepository.CountResponsesAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var exports = await exportRepository.ListAsync(surveyId, CallerId(), UtcNow(), cancellationToken).ConfigureAwait(false);
        return Result<SurveyExportsDto>.Success(new SurveyExportsDto
        {
            ResponseCount = count,
            DownloadNowLimit = ISurveyResponseExportService.DownloadNowLimit,
            BackgroundLimit = ISurveyResponseExportService.BackgroundLimit,
            Exports = [.. exports.Select(ToDto)]
        });
    }

    /// <inheritdoc />
    public async Task<Result<SurveyExportDto>> QueueAsync(int surveyId, string format, CancellationToken cancellationToken = default)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return Result<SurveyExportDto>.NotFound();
        }

        int count = await exportRepository.CountResponsesAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (count > ISurveyResponseExportService.BackgroundLimit)
        {
            return Result<SurveyExportDto>.Conflict(string.Create(CultureInfo.InvariantCulture,
                $"The survey has more than {ISurveyResponseExportService.BackgroundLimit:N0} responses, too many to export."));
        }

        int caller = CallerId();
        if (await exportRepository.FindPendingAsync(surveyId, caller, format, cancellationToken).ConfigureAwait(false) is { } pending)
        {
            return Result<SurveyExportDto>.Success(ToDto(pending));
        }

        var now = UtcNow();
        var export = await exportRepository.AddAsync(new SurveyResponseExportRecord
        {
            SurveyId = surveyId,
            Format = format,
            Status = SurveyResponseExportStatus.Queued,
            RequestedBy = caller,
            RequestedAt = now,
            NextAttemptAt = now,
            ExpiresAt = now + Retention
        }, cancellationToken).ConfigureAwait(false);
        LogQueued(export.SurveyResponseExportId, surveyId, format, caller);
        return Result<SurveyExportDto>.Success(ToDto(export));
    }

    /// <inheritdoc />
    public async Task<Result<SurveyExportFileDto>> GetFileAsync(int surveyId, int exportId, CancellationToken cancellationToken = default)
    {
        var file = await exportRepository.GetFileAsync(exportId, surveyId, CallerId(), UtcNow(), cancellationToken).ConfigureAwait(false);
        return file is null ? Result<SurveyExportFileDto>.NotFound() : Result<SurveyExportFileDto>.Success(ToDto(file));
    }

    /// <inheritdoc />
    public async Task<int> RunDueAsync(CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        foreach (var export in await exportRepository.GetDueAsync(now, DueBatch, cancellationToken).ConfigureAwait(false))
        {
            if (!await exportRepository.TryClaimAsync(export.SurveyResponseExportId, now, now + Lease, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            await RunAsync(export, export.Attempts + 1, now, cancellationToken).ConfigureAwait(false);
            return 1;
        }

        return 0;
    }

    /// <inheritdoc />
    public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        return exportRepository.DeleteExpiredAsync(UtcNow(), DeleteBatch, cancellationToken);
    }

    private async Task RunAsync(SurveyResponseExportRecord export, int attempt, DateTime now, CancellationToken cancellationToken)
    {
        int id = export.SurveyResponseExportId;
        if (attempt > MaxAttempts)
        {
            // Every attempt stopped without an outcome (a pod ended while building it).
            await FailAsync(id, attempt, string.Create(CultureInfo.InvariantCulture, $"The export stopped {MaxAttempts} times."), now, now, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        try
        {
            var survey = await surveyService.GetDetailAsync(export.SurveyId, cancellationToken).ConfigureAwait(false);
            var built = survey.IsSuccess ? await BuildAsync(survey.Value, export.Format, cancellationToken).ConfigureAwait(false) : null;
            if (built is null)
            {
                var goneAt = UtcNow();
                await FailAsync(id, attempt, "The survey no longer exists.", goneAt, goneAt, cancellationToken).ConfigureAwait(false);
                return;
            }

            await exportRepository.CompleteAsync(id, built.Value.File, built.Value.Count, UtcNow(), cancellationToken).ConfigureAwait(false);
            LogBuilt(id, export.SurveyId, export.Format, built.Value.Count, export.RequestedBy);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Stored for the list; the exception itself is logged here, never shown.
            string reason = ex is ExternalServiceException ? "MIS could not be reached." : "The export could not be built.";
            bool last = attempt >= MaxAttempts;
            LogBuildFailed(id, export.SurveyId, attempt, last, ex);
            // Timed from the failure, not the claim: a build that failed after minutes still waits the full delay.
            var failedAt = UtcNow();
            await FailAsync(id, attempt, reason, failedAt + RetryDelay, last ? failedAt : null, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Recorded only while this attempt still holds the export (see the repository).</summary>
    private Task<bool> FailAsync(int id, int attempt, string reason, DateTime nextAttemptAt, DateTime? failedAt, CancellationToken cancellationToken)
    {
        return exportRepository.RecordFailureAsync(id, attempt, reason, nextAttemptAt, failedAt, cancellationToken);
    }

    /// <summary>The survey's export file; null when its questions are gone (the survey was deleted meanwhile).</summary>
    private async Task<(SurveyResponseExportFile File, int Count)?> BuildAsync(SurveyDto survey, string format, CancellationToken cancellationToken)
    {
        var questionsResult = await questionService.GetAsync(survey.SurveyId, cancellationToken).ConfigureAwait(false);
        if (!questionsResult.IsSuccess)
        {
            return null;
        }

        var questions = questionsResult.Value;
        string anonymity = await GetAnonymityAsync(survey, cancellationToken).ConfigureAwait(false);
        var responses = await exportRepository.GetResponsesAsync(survey.SurveyId, cancellationToken).ConfigureAwait(false);

        var options = new Dictionary<int, string>();
        var entities = new Dictionary<int, string>();
        var persons = new Dictionary<int, string>();
        HashSet<int> askedOptions = [];
        HashSet<int> askedEntities = [];
        HashSet<int> askedPersons = [];
        var names = new SurveyExportNames(options, entities, persons);

        using var output = new MemoryStream();
        using (var writer = writerFactory.Create(format, output, SurveyExportValues.Headers(questions)))
        {
            int number = 0;
            foreach (var batch in responses.Chunk(BatchSize))
            {
                var answers = await exportRepository.GetAnswersAsync([.. batch.Select(r => r.SurveyResponseId)], cancellationToken)
                    .ConfigureAwait(false);
                var ids = SurveyExportValues.IdsToName(questions, answers);

                int[] newOptions = [.. ids.OptionIds.Where(askedOptions.Add)];
                if (newOptions.Length > 0)
                {
                    AddAll(options, await exportRepository.GetOptionNamesAsync(newOptions, cancellationToken).ConfigureAwait(false));
                }

                int[] newEntities = [.. ids.EntityIds.Where(askedEntities.Add)];
                if (newEntities.Length > 0)
                {
                    AddAll(entities, await browseRepository.GetEntityNamesAsync(newEntities, cancellationToken).ConfigureAwait(false));
                }

                int[] newPersons = [.. SurveyRespondents.PersonIdsToName(batch, anonymity).Concat(ids.PersonIds).Where(askedPersons.Add)];
                if (newPersons.Length > 0)
                {
                    // Throws when MIS fails: no file goes out without its names.
                    foreach (var person in await misService.GetPersonProfilesAsync(newPersons, cancellationToken).ConfigureAwait(false))
                    {
                        if (SurveyRespondents.FullName(person) is { } name)
                        {
                            persons.TryAdd(person.PersonId, name);
                        }
                    }
                }

                var byResponse = answers.ToLookup(a => a.SurveyResponseId);
                foreach (var row in batch)
                {
                    var first = byResponse[row.SurveyResponseId].GroupBy(a => a.QuestionId).ToDictionary(g => g.Key, g => g.First());
                    writer.WriteRow(SurveyExportValues.Row(row, ++number, anonymity, questions, first, names));
                }
            }

            writer.Complete();
        }

        return (new SurveyResponseExportFile(FileName(survey.Name, format), format, output.ToArray()), responses.Count);
    }

    private async Task<string> GetAnonymityAsync(SurveyDto survey, CancellationToken cancellationToken)
    {
        var lookups = await surveyService.GetLookupsAsync(cancellationToken).ConfigureAwait(false);
        return SurveyAnonymity.FromCodeName(lookups.AnonymousTypes.FirstOrDefault(t => t.CodeId == survey.SurveyAnonymousTypeId)?.Name);
    }

    private static void AddAll(Dictionary<int, string> into, IReadOnlyDictionary<int, string> from)
    {
        foreach ((int id, string name) in from)
        {
            into.TryAdd(id, name);
        }
    }

    /// <summary>"Survey name - responses - yyyy-MM-dd.ext", with characters no file system allows replaced.</summary>
    private string FileName(string surveyName, string format)
    {
        var stem = new StringBuilder();
        foreach (char c in surveyName.Trim())
        {
            stem.Append(char.IsControl(c) || c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c);
        }

        string name = stem.Length == 0 ? "Survey" : stem.ToString(0, Math.Min(stem.Length, MaxFileNameStem)).Trim();
        return string.Create(CultureInfo.InvariantCulture, $"{name} - responses - {UtcNow():yyyy-MM-dd}.{format}");
    }

    private int CallerId()
    {
        return int.TryParse(userContext.GetUserId(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0
            ? id
            : throw new InvalidOperationException("An export needs an authenticated caller with a person ID.");
    }

    private DateTime UtcNow()
    {
        return timeProvider.GetUtcNow().UtcDateTime;
    }

    private static SurveyExportFileDto ToDto(SurveyResponseExportFile file)
    {
        return new SurveyExportFileDto { FileName = file.FileName, ContentType = ExportFormats.ContentType(file.Format), Content = file.Content };
    }

    private static SurveyExportDto ToDto(SurveyResponseExportRecord export)
    {
        return new SurveyExportDto
        {
            ExportId = export.SurveyResponseExportId,
            Format = export.Format,
            Status = export.Status,
            RequestedAt = DateTime.SpecifyKind(export.RequestedAt, DateTimeKind.Utc),
            CompletedAt = export.CompletedAt is { } completed ? DateTime.SpecifyKind(completed, DateTimeKind.Utc) : null,
            ResponseCount = export.ResponseCount,
            FileName = export.FileName,
            ExpiresAt = DateTime.SpecifyKind(export.ExpiresAt, DateTimeKind.Utc)
        };
    }

    [LoggerMessage(EventId = 3220, Level = LogLevel.Information,
        Message = "Exported survey {SurveyId} as {Format}: {Count} responses, for {RequestedBy}")]
    private partial void LogExported(int surveyId, string format, int count, int requestedBy);

    [LoggerMessage(EventId = 3221, Level = LogLevel.Information,
        Message = "Queued response export {ExportId} of survey {SurveyId} as {Format} for {RequestedBy}")]
    private partial void LogQueued(int exportId, int surveyId, string format, int requestedBy);

    [LoggerMessage(EventId = 3222, Level = LogLevel.Information,
        Message = "Built response export {ExportId} of survey {SurveyId} as {Format}: {Count} responses, for {RequestedBy}")]
    private partial void LogBuilt(int exportId, int surveyId, string format, int count, int requestedBy);

    [LoggerMessage(EventId = 3223, Level = LogLevel.Warning,
        Message = "Response export {ExportId} of survey {SurveyId} failed on attempt {Attempt} (last: {Last})")]
    private partial void LogBuildFailed(int exportId, int surveyId, int attempt, bool last, Exception exception);
}
