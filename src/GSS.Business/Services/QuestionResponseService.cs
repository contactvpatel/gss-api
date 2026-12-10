using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Answer options of a question: only option-based question types take responses, and every response must be an
/// active one of the question's own department. A write replaces the whole set in one transaction. A question that
/// surveys use keeps the responses it has.
/// </summary>
public class QuestionResponseService(
    IQuestionResponseRepository questionResponseRepository,
    IQuestionRepository questionRepository,
    IResponseRepository responseRepository,
    IUnitOfWork unitOfWork,
    ILogger<QuestionResponseService> logger)
    : IQuestionResponseService
{
    private const string KeptBySurveys = "Responses of a Question that surveys use can't be removed.";

    /// <summary>Question types that offer a list of responses (names of the <c>QuestionTypeId</c> codes).</summary>
    public static readonly IReadOnlyList<string> OptionTypeNames =
    [
        "Drop Down",
        "Multiple CheckBox",
        "Multiple Radio Button",
        QuestionService.SingleCheckBoxTypeName,
        "Rating Options",
        "Rating Slider",
        QuestionTypeNames.Ranking
    ];

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionResponseDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var links = await questionResponseRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        if (links.Count == 0)
        {
            return [];
        }

        var questions = (await questionRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false)).ToDictionary(q => q.QuestionId);
        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        var responses = (await responseRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.ResponseId);
        return [.. links.GroupBy(l => l.QuestionId)
            .Where(g => questions.ContainsKey(g.Key))
            .Select(g => ToDto(questions[g.Key], (IReadOnlyList<QuestionType>)types, responses, g))
            .Where(d => d.ResponseIds.Count > 0)];
    }

    /// <inheritdoc />
    public async Task<Result<QuestionResponseDto>> GetByQuestionAsync(int questionId, CancellationToken cancellationToken = default)
    {
        var links = await questionResponseRepository.GetByQuestionAsync(questionId, cancellationToken).ConfigureAwait(false);
        var question = links.Count == 0 ? null : await questionRepository.GetByIdAsync(questionId, cancellationToken).ConfigureAwait(false);
        if (question is null)
        {
            return Result<QuestionResponseDto>.NotFound();
        }

        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        var responses = (await responseRepository.GetByDepartmentsAsync([question.DepartmentId], cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.ResponseId);
        var dto = ToDto(question, (IReadOnlyList<QuestionType>)types, responses, links);

        // Only links to the department's active responses are shown; a question with none of them has no responses.
        return dto.ResponseIds.Count == 0 ? Result<QuestionResponseDto>.NotFound() : Result<QuestionResponseDto>.Success(dto);
    }

    /// <inheritdoc />
    public async Task<Result<QuestionResponseDto>> CreateAsync(CreateQuestionResponseDto createDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createDto);

        var (rejection, active) = await CheckAsync(createDto.QuestionId, createDto.ResponseIds, cancellationToken).ConfigureAwait(false);
        if (rejection is not null)
        {
            return rejection.Value;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                // Under the question's lock, so two creates at once can't both find none and link each response twice.
                if (!await questionRepository.LockAsync(createDto.QuestionId, ct).ConfigureAwait(false))
                {
                    return Result<QuestionResponseDto>.NotFound();
                }

                // Links to responses that are no longer the department's active ones are never shown, so the
                // question reads as having none: they make way for the new ones.
                var current = await questionResponseRepository.GetByQuestionAsync(createDto.QuestionId, ct).ConfigureAwait(false);
                if (current.Any(l => active.Contains(l.ResponseId)))
                {
                    return Result<QuestionResponseDto>.Conflict("The Question already has Responses. Update them instead.");
                }

                if (current.Count > 0)
                {
                    await questionResponseRepository.DeleteRangeAsync(current, ct).ConfigureAwait(false);
                }

                await questionResponseRepository.AddRangeAsync(NewLinks(createDto.QuestionId, createDto.ResponseIds), ct).ConfigureAwait(false);
                logger.LogInformation("Question {QuestionId} got {Count} Responses", createDto.QuestionId, createDto.ResponseIds.Count);
                return await GetByQuestionAsync(createDto.QuestionId, ct).ConfigureAwait(false);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<QuestionResponseDto>> UpdateAsync(int questionId, UpdateQuestionResponseDto updateDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(updateDto);

        var (rejection, active) = await CheckAsync(questionId, updateDto.ResponseIds, cancellationToken).ConfigureAwait(false);
        if (rejection is not null)
        {
            return rejection.Value;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!await questionRepository.LockAsync(questionId, ct).ConfigureAwait(false))
                {
                    return Result<QuestionResponseDto>.NotFound();
                }

                // A question whose links all point at responses that are gone reads as having none: POST instead.
                var current = await questionResponseRepository.GetByQuestionAsync(questionId, ct).ConfigureAwait(false);
                if (!current.Any(l => active.Contains(l.ResponseId)))
                {
                    return Result<QuestionResponseDto>.NotFound();
                }

                // The first link of each response counts (the links come in display order). A repeat, from two creates
                // before the lock existed or from the GSS web app, is dropped: that takes nothing away from a survey.
                var byResponse = new Dictionary<int, QuestionResponse>();
                var repeats = new List<QuestionResponse>();
                foreach (var link in current)
                {
                    if (!byResponse.TryAdd(link.ResponseId, link))
                    {
                        repeats.Add(link);
                    }
                }

                var added = new List<QuestionResponse>();
                var reordered = new List<QuestionResponse>();
                for (int i = 0; i < updateDto.ResponseIds.Count; i++)
                {
                    int responseId = updateDto.ResponseIds[i];
                    if (!byResponse.Remove(responseId, out var link))
                    {
                        added.Add(new QuestionResponse { QuestionId = questionId, ResponseId = responseId, DisplayOrder = i + 1 });
                    }
                    else if (link.DisplayOrder != i + 1)
                    {
                        link.DisplayOrder = i + 1;
                        reordered.Add(link);
                    }
                }

                // What is left in the dictionary was not sent: unassign it. A link to a response that is gone is never
                // shown, so a caller cannot send it back; dropping it takes nothing from a survey.
                if (byResponse.Keys.Any(active.Contains) && await IsUsedBySurveysAsync(questionId, ct).ConfigureAwait(false))
                {
                    return Result<QuestionResponseDto>.Conflict(KeptBySurveys);
                }

                if (byResponse.Count > 0 || repeats.Count > 0)
                {
                    await questionResponseRepository.DeleteRangeAsync([.. byResponse.Values, .. repeats], ct).ConfigureAwait(false);
                }

                if (reordered.Count > 0 && !await questionResponseRepository.UpdateRangeAsync(reordered, ct).ConfigureAwait(false))
                {
                    return Result<QuestionResponseDto>.Conflict("The Question's Responses changed meanwhile. Reload and try again.");
                }

                if (added.Count > 0)
                {
                    await questionResponseRepository.AddRangeAsync(added, ct).ConfigureAwait(false);
                }

                logger.LogInformation("Question {QuestionId} Responses replaced, now {Count}", questionId, updateDto.ResponseIds.Count);
                return await GetByQuestionAsync(questionId, ct).ConfigureAwait(false);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<UsingSurveysDto> GetSurveysAsync(
        int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        var usages = await questionRepository.GetSurveyUsagesAsync([questionId], cancellationToken).ConfigureAwait(false);
        return SurveyUsages.ForCaller(usages, departmentIds);
    }

    /// <inheritdoc />
    public Task<Result<int>> DeleteAsync(int questionId, CancellationToken cancellationToken = default)
    {
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!await questionRepository.LockAsync(questionId, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                var current = await questionResponseRepository.GetByQuestionAsync(questionId, ct).ConfigureAwait(false);
                if (current.Count > 0)
                {
                    if (await IsUsedBySurveysAsync(questionId, ct).ConfigureAwait(false))
                    {
                        var shown = await GetByQuestionAsync(questionId, ct).ConfigureAwait(false);
                        if (shown.IsSuccess && shown.Value!.ResponseIds.Count > 0)
                        {
                            return Result<int>.Conflict(KeptBySurveys);
                        }
                    }

                    await questionResponseRepository.DeleteRangeAsync(current, ct).ConfigureAwait(false);
                    logger.LogInformation("Question {QuestionId} Responses removed, was {Count}", questionId, current.Count);
                }

                return Result<int>.Success(questionId);
            },
            logger,
            cancellationToken);
    }

    private async Task<bool> IsUsedBySurveysAsync(int questionId, CancellationToken cancellationToken)
    {
        return (await questionRepository.GetSurveyUsagesAsync([questionId], cancellationToken).ConfigureAwait(false)).Count > 0;
    }

    /// <summary>
    /// The rules of a write: the question exists and takes options (400 otherwise), and each response is an active one of
    /// its department (400). No rejection when the write may go ahead; then also the department's active response IDs.
    /// </summary>
    private async Task<(Result<QuestionResponseDto>? Rejection, IReadOnlySet<int> Active)> CheckAsync(
        int questionId, IReadOnlyList<int> responseIds, CancellationToken cancellationToken)
    {
        HashSet<int> known = [];
        var question = await questionRepository.GetByIdAsync(questionId, cancellationToken).ConfigureAwait(false);
        if (question is null)
        {
            return (Result<QuestionResponseDto>.NotFound(), known);
        }

        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        var type = types.FirstOrDefault(t => t.CodeId == question.QuestionTypeId);
        if (type is null || !OptionTypeNames.Contains(type.Name, StringComparer.OrdinalIgnoreCase))
        {
            return (Result<QuestionResponseDto>.Failure($"Question type '{type?.Name}' does not take Responses."), known);
        }

        var departmentResponses = await responseRepository.GetByDepartmentsAsync([question.DepartmentId], cancellationToken).ConfigureAwait(false);
        known.UnionWith(departmentResponses.Select(r => r.ResponseId));
        var unknown = responseIds.Where(id => !known.Contains(id)).ToList();
        return unknown.Count == 0
            ? (null, known)
            : (Result<QuestionResponseDto>.Failure($"Responses {string.Join(", ", unknown)} do not exist in the Question's Department."), known);
    }

    private static List<QuestionResponse> NewLinks(int questionId, IReadOnlyList<int> responseIds)
    {
        return [.. responseIds.Select((id, i) => new QuestionResponse { QuestionId = questionId, ResponseId = id, DisplayOrder = i + 1 })];
    }

    /// <summary>
    /// One question's DTO. Only links to active responses of the question's own department are shown (one deleted or
    /// moved since is left out of both lists), and a response linked twice is shown once, at its first place.
    /// </summary>
    private static QuestionResponseDto ToDto(
        Question question,
        IReadOnlyList<QuestionType> types,
        IReadOnlyDictionary<int, Response> responses,
        IEnumerable<QuestionResponse> links)
    {
        var shown = links
            .OrderBy(l => l.DisplayOrder)
            .ThenBy(l => l.QuestionResponseId)
            .Where(l => responses.TryGetValue(l.ResponseId, out var r) && r.DepartmentId == question.DepartmentId)
            .DistinctBy(l => l.ResponseId)
            .ToList();
        return new QuestionResponseDto
        {
            QuestionId = question.QuestionId,
            Question = question.Name,
            QuestionType = types.FirstOrDefault(t => t.CodeId == question.QuestionTypeId)?.Name ?? string.Empty,
            DepartmentId = question.DepartmentId,
            ResponseIds = [.. shown.Select(l => l.ResponseId)],
            ResponseNames = [.. shown.Select(l => responses[l.ResponseId].Name)]
        };
    }
}
