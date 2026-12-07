using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Helpers;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// A survey's questions. Reads use a fixed number of queries, whatever the number of questions. Each write runs in a
/// transaction that first locks the survey, so two writers of one survey run one after the other.
/// </summary>
public class SurveyQuestionService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository surveyTemplateRepository,
    ISurveyTemplateRegularExpressionRepository validationRepository,
    IRegularExpressionRepository regularExpressionRepository,
    ISectionRepository sectionRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyQuestionService> logger)
    : ISurveyQuestionService
{
    private static readonly string[] TypedAnswerTypes = ["Text Box", "Text Area (Multiline Text Box)"];

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AvailableQuestionDto>>> GetAvailableAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<AvailableQuestionDto>>.NotFound();
        }

        var questions = await surveyTemplateRepository
            .GetAvailableQuestionsAsync(surveyId, survey.DepartmentId, cancellationToken)
            .ConfigureAwait(false);
        var options = await GetOptionsAsync([.. questions.Select(q => q.QuestionId)], cancellationToken).ConfigureAwait(false);

        return Result<IReadOnlyList<AvailableQuestionDto>>.Success([.. questions.Select(q => new AvailableQuestionDto
        {
            QuestionId = q.QuestionId,
            Name = q.Name,
            QuestionTypeId = q.QuestionTypeId,
            QuestionTypeName = q.QuestionTypeName,
            Responses = [.. options[q.QuestionId]]
        })]);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyQuestionDto>>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<SurveyQuestionDto>>.NotFound();
        }

        var templates = await surveyTemplateRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<SurveyQuestionDto>>.Success(await BuildAsync(templates, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyQuestionDto>>> AddAsync(
        int surveyId, AddSurveyQuestionsDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var survey = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (survey is null)
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.NotFound();
                }

                var current = await surveyTemplateRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false);
                if (current.Count + dto.QuestionIds.Count > BatchLimits.MaxBatchSize)
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.Failure(
                        $"A Survey can have at most {BatchLimits.MaxBatchSize} questions.");
                }

                var questions = await surveyTemplateRepository.GetQuestionInfosAsync(dto.QuestionIds, ct).ConfigureAwait(false);
                var usable = questions
                    .Where(q => !q.IsDeleted && q.DepartmentId == survey.DepartmentId)
                    .Select(q => q.QuestionId)
                    .ToHashSet();
                int[] unknown = [.. dto.QuestionIds.Where(id => !usable.Contains(id))];
                if (unknown.Length > 0)
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.Failure(
                        $"Questions {string.Join(", ", unknown)} do not exist in the Survey's Department.");
                }

                int[] present = [.. dto.QuestionIds.Intersect(current.Select(t => t.QuestionId))];
                if (present.Length > 0)
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.Conflict(
                        $"Questions {string.Join(", ", present)} are already on the Survey.");
                }

                if (dto.SectionId is { } sectionId
                    && !await sectionRepository.IsInDepartmentsAsync(sectionId, [survey.DepartmentId], ct).ConfigureAwait(false))
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.Failure(
                        $"Section {sectionId} does not exist in the Survey's Department.");
                }

                // After the section's last question, so the section stays in one piece; at the end when it has none.
                var ordered = current.OrderBy(t => t.QuestionOrder).ThenBy(t => t.Id).ToList();
                int lastOfSection = ordered.FindLastIndex(t => t.SectionId == dto.SectionId);
                int insertAt = lastOfSection < 0 ? ordered.Count : lastOfSection + 1;
                int previous = insertAt == 0 ? 0 : ordered[insertAt - 1].QuestionOrder;
                List<SurveyTemplate> added = [.. dto.QuestionIds.Select((questionId, i) => new SurveyTemplate
                {
                    SurveyId = surveyId,
                    QuestionId = questionId,
                    QuestionOrder = previous + i + 1,
                    SectionId = dto.SectionId
                })];

                List<SurveyTemplate> later = ordered[insertAt..];
                for (int i = 0; i < later.Count; i++)
                {
                    later[i].QuestionOrder = previous + added.Count + i + 1;
                }

                if (later.Count > 0 && !await surveyTemplateRepository.UpdateOrderAsync(later, ct).ConfigureAwait(false))
                {
                    return Result<IReadOnlyList<SurveyQuestionDto>>.Conflict("The survey's questions changed. Reload and try again.");
                }

                await surveyTemplateRepository.AddRangeAsync(added, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} got {Count} questions", surveyId, added.Count);

                // Built from every question of the survey, so each added one carries its real row number.
                var all = await BuildAsync([.. current, .. added], ct).ConfigureAwait(false);
                var addedIds = added.Select(t => t.Id).ToHashSet();
                return Result<IReadOnlyList<SurveyQuestionDto>>.Success([.. all.Where(q => addedIds.Contains(q.SurveyTemplateId))]);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> UpdateAsync(
        int surveyId, int surveyTemplateId, UpdateSurveyQuestionDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<int>.NotFound();
                }

                var template = await surveyTemplateRepository.GetByIdAsync(surveyTemplateId, ct).ConfigureAwait(false);
                if (template is null || template.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                if (await ReplaceValidationsAsync(template, dto.Validations!, ct).ConfigureAwait(false) is { } rejection)
                {
                    return rejection;
                }

                template.IsMandatory = dto.IsMandatory!.Value;
                template.Remarks = dto.Remarks;
                if (!await surveyTemplateRepository.UpdateSettingsAsync(template, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                logger.LogInformation("Survey {SurveyId} question {SurveyTemplateId} settings changed", surveyId, surveyTemplateId);
                return Result<int>.Success(surveyTemplateId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> DeleteAsync(int surveyId, int surveyTemplateId, CancellationToken cancellationToken = default)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<int>.NotFound();
                }

                var template = await surveyTemplateRepository.GetByIdAsync(surveyTemplateId, ct).ConfigureAwait(false);
                if (template is null)
                {
                    // Already removed from this survey: a repeated delete succeeds.
                    return await surveyTemplateRepository.BelongsToSurveyAsync(surveyTemplateId, surveyId, ct).ConfigureAwait(false)
                        ? Result<int>.Success(surveyTemplateId)
                        : Result<int>.NotFound();
                }

                if (template.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                var rules = await surveyTemplateRepository
                    .FindRuleNamesUsingQuestionAsync(surveyId, template.QuestionId, ct)
                    .ConfigureAwait(false);
                if (rules.Count > 0)
                {
                    return Result<int>.Conflict($"The question is used by field rules: {string.Join(", ", rules)}.");
                }

                var validations = await validationRepository.GetByTemplatesAsync([surveyTemplateId], ct).ConfigureAwait(false);
                if (validations.Count > 0)
                {
                    await validationRepository.DeleteRangeAsync(validations, ct).ConfigureAwait(false);
                }

                await surveyTemplateRepository.DeleteAsync(template, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} question {SurveyTemplateId} removed", surveyId, surveyTemplateId);
                return Result<int>.Success(surveyTemplateId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> SaveLayoutAsync(int surveyId, SurveyLayoutDto layout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var survey = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (survey is null)
                {
                    return Result<int>.NotFound();
                }

                var current = await surveyTemplateRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false);
                var sections = await sectionRepository.GetByDepartmentsAsync([survey.DepartmentId], ct).ConfigureAwait(false);
                if (SurveyLayout.Check(layout, current, sections.Select(s => s.Id).ToHashSet()) is { } violation)
                {
                    return violation.ToResult<int>();
                }

                var changed = SurveyLayout.Apply(layout, current);
                if (changed.Count == 0)
                {
                    return Result<int>.Success(surveyId);
                }

                // Adding stops at the cap; only a survey filled by the legacy app can be over it.
                if (changed.Count > BatchLimits.MaxBatchSize)
                {
                    return Result<int>.Failure(BatchLimits.TooLarge(changed.Count));
                }

                if (!await surveyTemplateRepository.UpdateLayoutAsync(changed, ct).ConfigureAwait(false))
                {
                    return Result<int>.Conflict("The survey's questions changed. Reload and try again.");
                }

                logger.LogInformation("Survey {SurveyId} layout saved, {Count} questions moved", surveyId, changed.Count);
                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes the question's validations the requested ones, keeping one link per expression. A newly used expression
    /// must be active and the question typed, so a link made before either changed stays editable. Returns the
    /// rejection, or null.
    /// </summary>
    private async Task<Result<int>?> ReplaceValidationsAsync(
        SurveyTemplate template, IReadOnlyList<SurveyQuestionValidationInputDto> requested, CancellationToken cancellationToken)
    {
        int surveyTemplateId = template.Id;
        var existing = await validationRepository.GetByTemplatesAsync([surveyTemplateId], cancellationToken).ConfigureAwait(false);
        var kept = existing.GroupBy(v => v.RegularExpressionId).ToDictionary(g => g.Key, g => g.First());

        int[] newIds = [.. requested.Select(r => r.RegularExpressionId).Where(id => !kept.ContainsKey(id))];
        if (newIds.Length > 0)
        {
            // Only typed answers are checked against a regular expression.
            var questions = await surveyTemplateRepository
                .GetQuestionInfosAsync([template.QuestionId], cancellationToken)
                .ConfigureAwait(false);
            if (!questions.Any(q => TypedAnswerTypes.Contains(q.QuestionTypeName, StringComparer.OrdinalIgnoreCase)))
            {
                return Result<int>.Failure("Only a text question takes validations.");
            }

            var active = await regularExpressionRepository.FindByIdsAsync(newIds, cancellationToken).ConfigureAwait(false);
            int[] missing = [.. newIds.Except(active.Select(e => e.Id))];
            if (missing.Length > 0)
            {
                return Result<int>.Failure($"Regular Expressions {string.Join(", ", missing)} do not exist.");
            }
        }

        var wanted = requested.ToDictionary(r => r.RegularExpressionId, r => r.ValidationMessage);
        List<SurveyTemplateRegularExpression> removed =
            [.. existing.Where(v => !wanted.ContainsKey(v.RegularExpressionId) || !ReferenceEquals(kept[v.RegularExpressionId], v))];
        List<SurveyTemplateRegularExpression> changed = [];
        foreach (var (expressionId, link) in kept)
        {
            if (wanted.TryGetValue(expressionId, out string? message) && link.ValidationMessage != message)
            {
                link.ValidationMessage = message;
                changed.Add(link);
            }
        }

        List<SurveyTemplateRegularExpression> added = [.. newIds.Select(id => new SurveyTemplateRegularExpression
        {
            SurveyTemplateId = surveyTemplateId,
            RegularExpressionId = id,
            ValidationMessage = wanted[id]
        })];

        if (removed.Count > 0)
        {
            await validationRepository.DeleteRangeAsync(removed, cancellationToken).ConfigureAwait(false);
        }

        if (changed.Count > 0
            && !await validationRepository.UpdateRangeAsync(changed, cancellationToken).ConfigureAwait(false))
        {
            return Result<int>.Conflict("The question's validations changed. Reload and try again.");
        }

        if (added.Count > 0)
        {
            await validationRepository.AddRangeAsync(added, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>The survey questions as DTOs, in layout order with their row numbers.</summary>
    private async Task<IReadOnlyList<SurveyQuestionDto>> BuildAsync(
        IReadOnlyList<SurveyTemplate> templates, CancellationToken cancellationToken)
    {
        if (templates.Count == 0)
        {
            return [];
        }

        int[] questionIds = [.. templates.Select(t => t.QuestionId).Distinct()];
        var questions = (await surveyTemplateRepository.GetQuestionInfosAsync(questionIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(q => q.QuestionId);
        var options = await GetOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false);
        var validations = await validationRepository
            .GetByTemplatesAsync([.. templates.Select(t => t.Id)], cancellationToken)
            .ConfigureAwait(false);
        var expressions = (await regularExpressionRepository
                .FindByIdsAsync([.. validations.Select(v => v.RegularExpressionId).Distinct()], cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(e => e.Id);
        var validationsByTemplate = validations.ToLookup(v => v.SurveyTemplateId);

        return [.. SurveyLayout.ToRows(templates).SelectMany((row, index) => row.Select(t =>
        {
            questions.TryGetValue(t.QuestionId, out SurveyQuestionInfo? question);
            return new SurveyQuestionDto
            {
                SurveyTemplateId = t.Id,
                QuestionId = t.QuestionId,
                Name = question?.Name ?? string.Empty,
                Translations = QuestionTranslations.Parse(question?.LanguageMetadata),
                QuestionTypeId = question?.QuestionTypeId ?? 0,
                QuestionTypeName = question?.QuestionTypeName ?? string.Empty,
                Settings = QuestionSettings.Parse(question?.Settings),
                IsMandatory = t.IsMandatory,
                SectionId = t.SectionId,
                Remarks = t.Remarks,
                Row = index + 1,
                Responses = [.. options[t.QuestionId]],
                Validations = [.. validationsByTemplate[t.Id].Select(v => new SurveyQuestionValidationDto
                {
                    SurveyTemplateRegularExpressionId = v.Id,
                    RegularExpressionId = v.RegularExpressionId,
                    Name = expressions.GetValueOrDefault(v.RegularExpressionId)?.Name ?? string.Empty,
                    Pattern = expressions.GetValueOrDefault(v.RegularExpressionId)?.Pattern ?? string.Empty,
                    ValidationMessage = v.ValidationMessage
                })]
            };
        }))];
    }

    private async Task<ILookup<int, SurveyResponseOptionDto>> GetOptionsAsync(
        IReadOnlyList<int> questionIds, CancellationToken cancellationToken)
    {
        var options = await surveyTemplateRepository.GetQuestionOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false);
        return options.ToLookup(
            o => o.QuestionId,
            o => new SurveyResponseOptionDto
            {
                ResponseId = o.ResponseId,
                Name = o.Name,
                DisplayOrder = o.DisplayOrder,
                Translations = ResponseTranslations.Parse(o.LanguageMetadata)
            });
    }
}
