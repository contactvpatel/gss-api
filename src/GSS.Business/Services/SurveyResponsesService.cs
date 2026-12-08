using System.Globalization;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using Microsoft.Extensions.Logging;
using CoreMisService = GSS.Core.Interfaces.Services.IMisService;

namespace GSS.Business.Services;

/// <summary>
/// Reads a survey's responses for its owners, naming respondents from MIS once per request (after the database reads,
/// outside any transaction). Anonymous responses (<see cref="SurveyRespondents"/>) carry no name or entity, and their
/// people are never sent to MIS. No ID of a person, position or role is returned. MIS being down leaves names out.
/// </summary>
public partial class SurveyResponsesService(
    ISurveyService surveyService,
    ISurveyQuestionService questionService,
    ISurveyResponseBrowseRepository browseRepository,
    ISurveyResponseRepository responseRepository,
    CoreMisService misService,
    ILogger<SurveyResponsesService> logger) : ISurveyResponsesService
{
    private static readonly HashSet<string> EntityDropDowns = new(StringComparer.OrdinalIgnoreCase)
    {
        SurveyExternalOptionsService.RegionDropDown,
        SurveyExternalOptionsService.CenterDropDown,
        SurveyExternalOptionsService.ZoneDropDown
    };

    private static readonly HashSet<string> PersonDropDowns = new(StringComparer.OrdinalIgnoreCase)
    {
        SurveyExternalOptionsService.KathaSevakDropDown,
        SurveyExternalOptionsService.PujyaSaintDropDown
    };

    /// <inheritdoc />
    public async Task<Result<SurveyResponsePageDto>> GetPageAsync(int surveyId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        string? anonymity = await GetAnonymityAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (anonymity is null)
        {
            return Result<SurveyResponsePageDto>.NotFound();
        }

        var rows = await browseRepository.GetPageAsync(surveyId, page, pageSize, cancellationToken).ConfigureAwait(false);
        var names = await GetNamesAsync(SurveyRespondents.PersonIdsToName(rows.Rows, anonymity), cancellationToken).ConfigureAwait(false);
        int first = ((page - 1) * pageSize) + 1;
        return Result<SurveyResponsePageDto>.Success(new SurveyResponsePageDto
        {
            Items = [.. rows.Rows.Select((row, i) => Item(row, first + i, anonymity, names))],
            Page = page,
            PageSize = pageSize,
            Total = rows.Total,
            HasMore = (long)page * pageSize < rows.Total,
            NamesUnavailable = names is null
        });
    }

    /// <inheritdoc />
    public async Task<Result<SurveyResponseDetailDto>> GetAsync(int surveyId, int surveyResponseId, CancellationToken cancellationToken = default)
    {
        string? anonymity = await GetAnonymityAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (anonymity is null)
        {
            return Result<SurveyResponseDetailDto>.NotFound();
        }

        var place = await browseRepository.GetPlaceAsync(surveyId, surveyResponseId, cancellationToken).ConfigureAwait(false);
        if (place is null)
        {
            return Result<SurveyResponseDetailDto>.NotFound();
        }

        var answers = (await responseRepository.GetAnswersAsync(surveyResponseId, cancellationToken).ConfigureAwait(false))
            .GroupBy(a => a.QuestionId)
            .Select(g => g.First())
            .ToList();
        var questions = await questionService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!questions.IsSuccess)
        {
            // Deleted between the reads.
            return Result<SurveyResponseDetailDto>.NotFound();
        }

        var types = questions.Value.GroupBy(q => q.QuestionId).ToDictionary(g => g.Key, g => g.First().QuestionTypeName.Trim());
        var external = answers
            .Where(a => a.ResponseId is not null && types.TryGetValue(a.QuestionId, out string? type)
                && (EntityDropDowns.Contains(type) || PersonDropDowns.Contains(type)))
            .Select(a => (a.QuestionId, Id: a.ResponseId!.Value, IsPerson: PersonDropDowns.Contains(types[a.QuestionId])))
            .ToList();

        var entityNames = await browseRepository.GetEntityNamesAsync(
            [.. external.Where(e => !e.IsPerson).Select(e => e.Id).Distinct()], cancellationToken).ConfigureAwait(false);
        var names = await GetNamesAsync(
            [.. SurveyRespondents.PersonIdsToName([place.Row], anonymity).Concat(external.Where(e => e.IsPerson).Select(e => e.Id)).Distinct()],
            cancellationToken).ConfigureAwait(false);

        var item = Item(place.Row, place.Number, anonymity, names);
        return Result<SurveyResponseDetailDto>.Success(new SurveyResponseDetailDto
        {
            SurveyResponseId = item.SurveyResponseId,
            Number = place.Number,
            Total = place.Total,
            PreviousId = place.PreviousId,
            NextId = place.NextId,
            Anonymous = item.Anonymous,
            Name = item.Name,
            SubjectName = item.SubjectName,
            EntityName = item.EntityName,
            Created = item.Created,
            LastUpdated = item.LastUpdated,
            Answers = [.. answers.Select(a => new SurveyLaunchAnswerDto { QuestionId = a.QuestionId, ResponseId = a.ResponseId, Value = a.Value })],
            ExternalOptions = external.ToDictionary(
                e => e.QuestionId,
                e => (IReadOnlyList<SurveyExternalOptionDto>)
                [
                    new SurveyExternalOptionDto
                    {
                        Value = e.Id,
                        Label = (e.IsPerson ? names?.GetValueOrDefault(e.Id) : entityNames.GetValueOrDefault(e.Id))
                            ?? "#" + e.Id.ToString(CultureInfo.InvariantCulture)
                    }
                ]),
            NamesUnavailable = names is null
        });
    }

    /// <summary>The survey's anonymity; null when the survey is missing.</summary>
    private async Task<string?> GetAnonymityAsync(int surveyId, CancellationToken cancellationToken)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return null;
        }

        var lookups = await surveyService.GetLookupsAsync(cancellationToken).ConfigureAwait(false);
        return SurveyAnonymity.FromCodeName(lookups.AnonymousTypes.FirstOrDefault(t => t.CodeId == survey.Value.SurveyAnonymousTypeId)?.Name);
    }

    /// <summary>MIS names by person ID; null when MIS failed (the failure is logged here, once).</summary>
    private async Task<IReadOnlyDictionary<int, string>?> GetNamesAsync(IReadOnlyList<int> personIds, CancellationToken cancellationToken)
    {
        if (personIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        try
        {
            var persons = await misService.GetPersonProfilesAsync(personIds, cancellationToken).ConfigureAwait(false);
            return persons
                .Select(p => (p.PersonId, Name: SurveyRespondents.FullName(p)))
                .Where(p => p.Name is not null)
                .GroupBy(p => p.PersonId)
                .ToDictionary(g => g.Key, g => g.First().Name!);
        }
        catch (ExternalServiceException ex)
        {
            LogNamesUnavailable(logger, ex.Failure, ex);
            return null;
        }
    }

    private static SurveyResponseListItemDto Item(
        SurveyResponseRow row, int number, string anonymity, IReadOnlyDictionary<int, string>? names)
    {
        bool anonymous = SurveyRespondents.IsAnonymous(anonymity, row.PersonId);
        return new SurveyResponseListItemDto
        {
            SurveyResponseId = row.SurveyResponseId,
            Number = number,
            Anonymous = anonymous,
            Name = anonymous ? null : names?.GetValueOrDefault(SurveyRespondents.RespondentId(row)),
            SubjectName = anonymous || SurveyRespondents.SubjectId(row) is not { } subject ? null : names?.GetValueOrDefault(subject),
            EntityName = anonymous ? null : row.EntityName,
            // Legacy datetime as stored, sent as UTC (as the answer records are).
            // An anonymous response gives the day only: the host is told the exact time of every save with the person,
            // so the time would identify them.
            Created = DateTime.SpecifyKind(anonymous ? row.Created.Date : row.Created, DateTimeKind.Utc),
            LastUpdated = DateTime.SpecifyKind(anonymous ? row.LastUpdated.Date : row.LastUpdated, DateTimeKind.Utc)
        };
    }

    [LoggerMessage(EventId = 3217, Level = LogLevel.Warning,
        Message = "Respondent names could not be loaded from MIS ({Failure}); responses are shown without them")]
    private static partial void LogNamesUnavailable(ILogger logger, ExternalServiceFailure failure, Exception exception);
}
