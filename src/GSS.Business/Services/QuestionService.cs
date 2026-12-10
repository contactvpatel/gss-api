using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Base;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Mapster;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Question business rules: the question type exists, a text is unique within its department and type, a question
/// surveys use keeps its type and department, and one used by an active survey template, or with collected answers,
/// can't be deleted. A single-checkbox question gets fixed options, and a type change removes responses that no longer
/// fit.
/// </summary>
public class QuestionService(
    IQuestionRepository questionRepository,
    IResponseRepository responseRepository,
    IQuestionResponseRepository questionResponseRepository,
    IUnitOfWork unitOfWork,
    ILogger<QuestionService> logger)
    : EntityServiceBase<Question, QuestionDto, CreateQuestionDto, UpdateQuestionDto>(questionRepository, logger),
        IQuestionService
{
    /// <summary>Name of the question type whose options are fixed (a code of the <c>QuestionTypeId</c> group).</summary>
    public const string SingleCheckBoxTypeName = "Single Checkbox";

    /// <summary>The two options of a single-checkbox question, in display order.</summary>
    private static readonly string[] SingleCheckBoxOptions = ["Checked", "Unchecked"];

    /// <inheritdoc />
    protected override string EntityName => "Question";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateQuestionDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.DepartmentId, d.QuestionTypeId, d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(Question Current, UpdateQuestionDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // A survey's settings, rules and answers fit the type a question had when they were made, and in another
        // department the question loses its responses.
        static bool Retyped((Question Current, UpdateQuestionDto UpdateDto) u) =>
            u.UpdateDto.QuestionTypeId is { } type && type != u.Current.QuestionTypeId;
        int[] changed =
        [
            .. updates
                .Where(u => Retyped(u) || (u.UpdateDto.DepartmentId is { } department && department != u.Current.DepartmentId))
                .Select(u => u.Current.Id)
        ];
        if (changed.Length > 0)
        {
            var usages = await questionRepository.GetSurveyUsagesAsync(changed, cancellationToken).ConfigureAwait(false);
            var used = usages.Select(u => u.UsedId).ToHashSet();
            if (updates.Any(u => used.Contains(u.Current.Id) && Retyped(u)))
            {
                return RuleViolation.Conflict("The type of a Question used by surveys can't be changed.");
            }

            if (used.Count > 0)
            {
                return RuleViolation.Conflict("The Department of a Question used by surveys can't be changed.");
            }
        }

        // A null field keeps the current value, so the rules run on the values the row will have.
        return await ValidateAsync(
            [.. updates.Select(u => (
                u.UpdateDto.DepartmentId ?? u.Current.DepartmentId,
                u.UpdateDto.QuestionTypeId ?? u.Current.QuestionTypeId,
                u.UpdateDto.Name ?? u.Current.Name,
                ExcludeId: u.Current.Id))],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A question used by an active survey template can't be deleted (409), nor one with collected answers: the exports
    /// leave out the answers to a deleted question. One query each.
    /// </summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<Question> entities, CancellationToken cancellationToken)
    {
        int[] ids = [.. entities.Select(e => e.Id)];
        var onTemplates = await questionRepository.FindIdsWithActiveSurveyTemplatesAsync(ids, cancellationToken).ConfigureAwait(false);
        if (RuleViolation.ConflictIfAny(onTemplates, "Questions used by active Survey Templates can't be deleted.") is { } conflict)
        {
            return conflict;
        }

        // None is on a survey now, so any use left is collected answers.
        var usages = await questionRepository.GetSurveyUsagesAsync(ids, cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(
            [.. usages.Select(u => u.UsedId).Distinct()], "Questions with collected answers can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<QuestionDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var rows = await questionRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<QuestionDto>>();
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int questionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return questionRepository.IsInDepartmentsAsync(questionId, departmentIds, cancellationToken);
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
    public async Task<IReadOnlyList<QuestionTypeDto>> GetQuestionTypesAsync(CancellationToken cancellationToken = default)
    {
        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        return types.Adapt<IReadOnlyList<QuestionTypeDto>>();
    }

    /// <inheritdoc />
    public async Task<Result<QuestionDto>> UpdateWithOptionsAsync(
        int questionId, UpdateQuestionDto updateDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(updateDto);

        if (updateDto.QuestionTypeId is null && updateDto.DepartmentId is null)
        {
            return await UpdateAsync(questionId, updateDto, cancellationToken).ConfigureAwait(false);
        }

        // Lookup before the transaction: nothing is held while it reads.
        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var previous = await questionRepository.GetByIdAsync(questionId, ct).ConfigureAwait(false);
                var updated = await UpdateAsync(questionId, updateDto, ct).ConfigureAwait(false);
                if (updated.IsSuccess && previous is not null)
                {
                    string? TypeName(int? typeId) => types.FirstOrDefault(t => t.CodeId == typeId)?.Name;
                    bool moved = updated.Value!.DepartmentId != previous.DepartmentId;
                    if (moved || updated.Value.QuestionTypeId != previous.QuestionTypeId)
                    {
                        await FitResponsesAsync(
                            updated.Value, TypeName(previous.QuestionTypeId), TypeName(updated.Value.QuestionTypeId), moved, ct).ConfigureAwait(false);
                    }
                }

                return updated;
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// After a type change: a list of responses carries over to another list type. Otherwise the responses are removed,
    /// and a single-checkbox question gets its fixed options. After a move the responses are always removed (they belong
    /// to the old department, and a question offers only its own department's), and a single-checkbox question gets the
    /// new department's fixed options.
    /// </summary>
    private async Task FitResponsesAsync(
        QuestionDto question, string? previousType, string? newType, bool moved, CancellationToken cancellationToken)
    {
        static bool IsSingleCheckBox(string? type) => string.Equals(type, SingleCheckBoxTypeName, StringComparison.OrdinalIgnoreCase);

        bool toSingleCheckBox = IsSingleCheckBox(newType);
        if (!moved && !toSingleCheckBox && !IsSingleCheckBox(previousType)
            && newType is not null && QuestionResponseService.OptionTypeNames.Contains(newType, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var links = await questionResponseRepository.GetByQuestionAsync(question.QuestionId, cancellationToken).ConfigureAwait(false);
        if (links.Count > 0)
        {
            await questionResponseRepository.DeleteRangeAsync(links, cancellationToken).ConfigureAwait(false);
        }

        if (toSingleCheckBox)
        {
            await AddSingleCheckBoxOptionsAsync(question.QuestionId, question.DepartmentId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<Result<QuestionDto>> CreateWithOptionsAsync(CreateQuestionDto createDto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createDto);

        // Lookup before the transaction: nothing is held while it reads.
        var types = await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false);
        bool singleCheckBox = types.Any(t => t.CodeId == createDto.QuestionTypeId
            && string.Equals(t.Name, SingleCheckBoxTypeName, StringComparison.OrdinalIgnoreCase));

        if (!singleCheckBox)
        {
            return await CreateAsync(createDto, cancellationToken).ConfigureAwait(false);
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var created = await CreateAsync(createDto, ct).ConfigureAwait(false);
                if (!created.IsSuccess)
                {
                    return created;
                }

                await AddSingleCheckBoxOptionsAsync(created.Value!.QuestionId, createDto.DepartmentId, ct).ConfigureAwait(false);
                return created;
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Links the question to the department's "Checked" and "Unchecked" responses, creating a response that does not exist yet.</summary>
    private async Task AddSingleCheckBoxOptionsAsync(int questionId, int departmentId, CancellationToken cancellationToken)
    {
        List<QuestionResponse> links = [];
        for (int i = 0; i < SingleCheckBoxOptions.Length; i++)
        {
            string name = SingleCheckBoxOptions[i];
            var response = await responseRepository.FindByNameAsync(name, departmentId, cancellationToken).ConfigureAwait(false)
                ?? await responseRepository.AddAsync(new Response { Name = name, DepartmentId = departmentId }, cancellationToken).ConfigureAwait(false);

            links.Add(new QuestionResponse { QuestionId = questionId, ResponseId = response.ResponseId, DisplayOrder = i + 1 });
        }

        await questionResponseRepository.AddRangeAsync(links, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The rules of a write: every question type exists (400), and no (department, type, text) triple repeats in the
    /// request or matches another active question (409; one query per distinct triple).
    /// </summary>
    private async Task<RuleViolation?> ValidateAsync(
        IReadOnlyList<(int DepartmentId, int QuestionTypeId, string Name, int ExcludeId)> rows,
        CancellationToken cancellationToken)
    {
        var knownTypes = (await questionRepository.GetQuestionTypesAsync(cancellationToken).ConfigureAwait(false))
            .Select(t => t.CodeId)
            .ToHashSet();

        var seen = new HashSet<(int, int, string)>();
        foreach (var (departmentId, typeId, name, excludeId) in rows)
        {
            if (!knownTypes.Contains(typeId))
            {
                return RuleViolation.Invalid($"Question Type {typeId} does not exist.");
            }

            if (!seen.Add((departmentId, typeId, name.ToUpperInvariant())))
            {
                return RuleViolation.Conflict($"Question '{name}' appears more than once for this Department and Question Type.");
            }

            if (await questionRepository.ExistsAsync(name, departmentId, typeId, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Question '{name}' already exists for this Department and Question Type.");
            }
        }

        return null;
    }
}
