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
/// active one of the question's own department. A write replaces the whole set in one transaction.
/// </summary>
public class QuestionResponseService(
    IQuestionResponseRepository questionResponseRepository,
    IQuestionRepository questionRepository,
    IResponseRepository responseRepository,
    IUnitOfWork unitOfWork,
    ILogger<QuestionResponseService> logger)
    : IQuestionResponseService
{
    /// <summary>Question types that offer a list of responses (names of the <c>QuestionTypeId</c> codes).</summary>
    public static readonly IReadOnlyList<string> OptionTypeNames =
    [
        "Drop Down",
        "Multiple CheckBox",
        "Multiple Radio Button",
        QuestionService.SingleCheckBoxTypeName,
        "Rating Options",
        "Rating Slider",
        "Reorder Response Options"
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
        var responses = (await responseRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.ResponseId, r => r.Name);
        return [.. links.GroupBy(l => l.QuestionId)
            .Where(g => questions.ContainsKey(g.Key))
            .Select(g => ToDto(questions[g.Key], (IReadOnlyList<QuestionType>)types, responses, g))];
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
        var responses = (await responseRepository.GetByDepartmentsAsync([question.DepartmentId], cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.ResponseId, r => r.Name);
        return Result<QuestionResponseDto>.Success(ToDto(question, (IReadOnlyList<QuestionType>)types, responses, links));
    }

    /// <inheritdoc />
    public async Task<Result<QuestionResponseDto>> CreateAsync(CreateQuestionResponseDto createDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createDto);

        var rejection = await CheckAsync(createDto.QuestionId, createDto.ResponseIds, cancellationToken).ConfigureAwait(false);
        if (rejection is not null)
        {
            return rejection.Value;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var current = await questionResponseRepository.GetByQuestionAsync(createDto.QuestionId, ct).ConfigureAwait(false);
                if (current.Count > 0)
                {
                    return Result<QuestionResponseDto>.Conflict("The Question already has Responses. Update them instead.");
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

        var rejection = await CheckAsync(questionId, updateDto.ResponseIds, cancellationToken).ConfigureAwait(false);
        if (rejection is not null)
        {
            return rejection.Value;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var current = await questionResponseRepository.GetByQuestionAsync(questionId, ct).ConfigureAwait(false);
                if (current.Count == 0)
                {
                    return Result<QuestionResponseDto>.NotFound();
                }

                var byResponse = current.ToDictionary(l => l.ResponseId);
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

                // What is left in the dictionary was not sent: unassign it.
                if (byResponse.Count > 0)
                {
                    await questionResponseRepository.DeleteRangeAsync([.. byResponse.Values], ct).ConfigureAwait(false);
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
    public async Task<Result<int>> DeleteAsync(int questionId, CancellationToken cancellationToken = default)
    {
        var current = await questionResponseRepository.GetByQuestionAsync(questionId, cancellationToken).ConfigureAwait(false);
        if (current.Count > 0)
        {
            await questionResponseRepository.DeleteRangeAsync(current, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Question {QuestionId} Responses removed, was {Count}", questionId, current.Count);
        }

        return Result<int>.Success(questionId);
    }

    /// <summary>
    /// The rules of a write: the question exists and takes options (400 otherwise), and each response is an active one of
    /// its department (400). Null when the write may go ahead.
    /// </summary>
    private async Task<Result<QuestionResponseDto>?> CheckAsync(int questionId, IReadOnlyList<int> responseIds, CancellationToken cancellationToken)
    {
        var question = await questionRepository.GetByIdAsync(questionId, cancellationToken).ConfigureAwait(false);
        if (question is null)
        {
            return Result<QuestionResponseDto>.NotFound();
        }

        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        var type = types.FirstOrDefault(t => t.CodeId == question.QuestionTypeId);
        if (type is null || !OptionTypeNames.Contains(type.Name, StringComparer.OrdinalIgnoreCase))
        {
            return Result<QuestionResponseDto>.Failure($"Question type '{type?.Name}' does not take Responses.");
        }

        var departmentResponses = await responseRepository.GetByDepartmentsAsync([question.DepartmentId], cancellationToken).ConfigureAwait(false);
        var known = departmentResponses.Select(r => r.ResponseId).ToHashSet();
        var unknown = responseIds.Where(id => !known.Contains(id)).ToList();
        return unknown.Count == 0
            ? null
            : Result<QuestionResponseDto>.Failure($"Responses {string.Join(", ", unknown)} do not exist in the Question's Department.");
    }

    private static List<QuestionResponse> NewLinks(int questionId, IReadOnlyList<int> responseIds)
    {
        return [.. responseIds.Select((id, i) => new QuestionResponse { QuestionId = questionId, ResponseId = id, DisplayOrder = i + 1 })];
    }

    /// <summary>One question's DTO; a link to a response that is no longer active is left out of both lists.</summary>
    private static QuestionResponseDto ToDto(
        Question question,
        IReadOnlyList<QuestionType> types,
        IReadOnlyDictionary<int, string> responseNames,
        IEnumerable<QuestionResponse> links)
    {
        var shown = links
            .OrderBy(l => l.DisplayOrder)
            .ThenBy(l => l.QuestionResponseId)
            .Where(l => responseNames.ContainsKey(l.ResponseId))
            .ToList();
        return new QuestionResponseDto
        {
            QuestionId = question.QuestionId,
            Question = question.Name,
            QuestionType = types.FirstOrDefault(t => t.CodeId == question.QuestionTypeId)?.Name ?? string.Empty,
            DepartmentId = question.DepartmentId,
            ResponseIds = [.. shown.Select(l => l.ResponseId)],
            ResponseNames = [.. shown.Select(l => responseNames[l.ResponseId])]
        };
    }
}
