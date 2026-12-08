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
/// A survey's field rules. Reads use a fixed number of queries, whatever the number of rules. Each write runs in a
/// transaction that first locks the survey. The rows of a rule are never updated in place: a save keeps the rows sent
/// unchanged, deletes the others and inserts the new ones, and never switches the rule on or off (only
/// <see cref="SetActiveAsync"/> does). <c>SurveyTemplate.IsConditional</c> is never written. Branches (sections shown,
/// hidden or gone to, and the end of the survey) live in <c>dbo.SurveyFieldRuleBranch</c>, and effects (questions made
/// required, enabled, disabled or given an answer) in <c>dbo.SurveyFieldRuleEffect</c>; the legacy app reads neither,
/// and a save without branches or effects keeps the stored ones.
/// </summary>
public class SurveyFieldRuleService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository surveyTemplateRepository,
    IResponseRepository responseRepository,
    ISurveyFieldRuleRepository ruleRepository,
    ISurveyFieldRuleConditionRepository conditionRepository,
    ISurveyFieldRuleActionRepository actionRepository,
    ISurveyFieldRuleBranchRepository branchRepository,
    ISurveyFieldRuleEffectRepository effectRepository,
    ISectionRepository sectionRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyFieldRuleService> logger)
    : ISurveyFieldRuleService
{
    private const string LogicalOperatorGroup = "LogicalOperatorId";
    private const string ComparisonOperatorGroup = "ComparisonOperatorId";
    private const string ActionGroup = "ActionId";

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyFieldRuleDto>>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<SurveyFieldRuleDto>>.NotFound();
        }

        var rules = await ruleRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (rules.Count == 0)
        {
            return Result<IReadOnlyList<SurveyFieldRuleDto>>.Success([]);
        }

        int[] ruleIds = [.. rules.Select(r => r.Id)];
        var conditions = await conditionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        var actions = await actionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        var branches = await branchRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        var effects = await effectRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);

        return Result<IReadOnlyList<SurveyFieldRuleDto>>.Success(
            await BuildAsync(rules, conditions, actions, branches, effects, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<Result<SurveyFieldRuleDto>> CreateAsync(
        int surveyId, SaveSurveyFieldRuleDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<SurveyFieldRuleDto>.NotFound();
                }

                var codes = await surveyRepository.GetCodesAsync(ct).ConfigureAwait(false);
                dto = dto with { Branches = dto.Branches ?? [], Effects = dto.Effects ?? [] };
                var changes = SurveyFieldRuleCheck.Match(dto, [], [], [], []);
                var violation = CheckLogicalOperator(dto.LogicalOperatorId, codes)
                    ?? SurveyFieldRuleCheck.Check(dto, changes, await GetContextAsync(surveyId, codes, ct).ConfigureAwait(false));
                if (violation is not null)
                {
                    return violation.ToResult<SurveyFieldRuleDto>();
                }

                SurveyFieldRule rule = new() { SurveyId = surveyId, Name = dto.Name, LogicalOperatorId = dto.LogicalOperatorId };
                await ruleRepository.AddAsync(rule, ct).ConfigureAwait(false);
                var (conditions, actions, branches, effects) = await AddRowsAsync(rule.Id, changes, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} field rule {SurveyFieldRuleId} created", surveyId, rule.Id);

                var built = await BuildAsync([rule], conditions, actions, branches, effects, ct).ConfigureAwait(false);
                return Result<SurveyFieldRuleDto>.Success(built[0]);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> UpdateAsync(
        int surveyId, int surveyFieldRuleId, SaveSurveyFieldRuleDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<int>.NotFound();
                }

                var rule = await ruleRepository.GetByIdAsync(surveyFieldRuleId, ct).ConfigureAwait(false);
                if (rule is null || rule.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                var conditions = await conditionRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var actions = await actionRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var branches = await branchRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var effects = await effectRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var codes = await surveyRepository.GetCodesAsync(ct).ConfigureAwait(false);
                var changes = SurveyFieldRuleCheck.Match(dto, conditions, actions, branches, effects);

                // Without branches or effects in the request the stored ones stay, and are what the rule is checked with.
                var whole = dto with
                {
                    Branches = dto.Branches ?? [.. branches.Select(ToInput)],
                    Effects = dto.Effects ?? [.. effects.Select(ToInput)]
                };
                if (whole.Actions.Count == 0 && whole.Branches!.Count == 0 && whole.Effects!.Count == 0)
                {
                    return Result<int>.Failure("At least one action is required.");
                }

                var violation = (dto.LogicalOperatorId == rule.LogicalOperatorId
                        ? null
                        : CheckLogicalOperator(dto.LogicalOperatorId, codes))
                    ?? SurveyFieldRuleCheck.Check(whole, changes, await GetContextAsync(surveyId, codes, ct).ConfigureAwait(false));
                if (violation is not null)
                {
                    return violation.ToResult<int>();
                }

                if (dto.Name == rule.Name && dto.LogicalOperatorId == rule.LogicalOperatorId && changes.IsEmpty)
                {
                    return Result<int>.Success(surveyFieldRuleId);
                }

                await DeleteRowsAsync(changes.RemovedConditions, changes.RemovedActions, changes.RemovedBranches, changes.RemovedEffects, ct)
                    .ConfigureAwait(false);
                await AddRowsAsync(surveyFieldRuleId, changes, ct).ConfigureAwait(false);

                // Written even when only rows changed, so the rule's audit stamp shows the save.
                rule.Name = dto.Name;
                rule.LogicalOperatorId = dto.LogicalOperatorId;
                if (!await ruleRepository.UpdateAsync(rule, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                logger.LogInformation("Survey {SurveyId} field rule {SurveyFieldRuleId} changed", surveyId, surveyFieldRuleId);
                return Result<int>.Success(surveyFieldRuleId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> SetActiveAsync(
        int surveyId, int surveyFieldRuleId, bool active, CancellationToken cancellationToken = default)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<int>.NotFound();
                }

                var rule = await ruleRepository.GetByIdAsync(surveyFieldRuleId, ct).ConfigureAwait(false);
                if (rule is null || rule.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                if (rule.IsActive == active)
                {
                    return Result<int>.Success(surveyFieldRuleId);
                }

                rule.IsActive = active;
                if (!await ruleRepository.UpdateActiveAsync(rule, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                logger.LogInformation(
                    "Survey {SurveyId} field rule {SurveyFieldRuleId} switched {State}", surveyId, surveyFieldRuleId, active ? "on" : "off");
                return Result<int>.Success(surveyFieldRuleId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<int>> DeleteAsync(int surveyId, int surveyFieldRuleId, CancellationToken cancellationToken = default)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                if (await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false) is null)
                {
                    return Result<int>.NotFound();
                }

                var rule = await ruleRepository.GetByIdAsync(surveyFieldRuleId, ct).ConfigureAwait(false);
                if (rule is null)
                {
                    // Already deleted from this survey: a repeated delete succeeds.
                    return await ruleRepository.BelongsToSurveyAsync(surveyFieldRuleId, surveyId, ct).ConfigureAwait(false)
                        ? Result<int>.Success(surveyFieldRuleId)
                        : Result<int>.NotFound();
                }

                if (rule.SurveyId != surveyId)
                {
                    return Result<int>.NotFound();
                }

                var conditions = await conditionRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var actions = await actionRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var branches = await branchRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                var effects = await effectRepository.GetByRulesAsync([surveyFieldRuleId], ct).ConfigureAwait(false);
                await DeleteRowsAsync(conditions, actions, branches, effects, ct).ConfigureAwait(false);
                await ruleRepository.DeleteAsync(rule, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} field rule {SurveyFieldRuleId} deleted", surveyId, surveyFieldRuleId);
                return Result<int>.Success(surveyFieldRuleId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    private static RuleViolation? CheckLogicalOperator(int logicalOperatorId, IReadOnlyList<SurveyCode> codes)
    {
        return codes.Any(c => c.GroupName == LogicalOperatorGroup && c.CodeId == logicalOperatorId)
            ? null
            : RuleViolation.Invalid($"Logical operator {logicalOperatorId} does not exist.");
    }

    /// <summary>What new rows are checked against: the survey's questions, their options and the active codes.</summary>
    private async Task<SurveyFieldRuleContext> GetContextAsync(
        int surveyId, IReadOnlyList<SurveyCode> codes, CancellationToken cancellationToken)
    {
        var templates = await surveyTemplateRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        int[] questionIds = [.. templates.Select(t => t.QuestionId).Distinct()];
        var infos = await surveyTemplateRepository.GetQuestionInfosAsync(questionIds, cancellationToken).ConfigureAwait(false);
        var types = infos.ToDictionary(q => q.QuestionId, q => q.QuestionTypeName);
        var options = await surveyTemplateRepository.GetQuestionOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false);

        return new SurveyFieldRuleContext(
            questionIds.ToDictionary(id => id, id => types.GetValueOrDefault(id, string.Empty)),
            options.GroupBy(o => o.QuestionId)
                .ToDictionary(g => g.Key, g => (IReadOnlySet<int>)g.Select(o => o.ResponseId).ToHashSet()),
            codes.Where(c => c.GroupName == ComparisonOperatorGroup).ToDictionary(c => c.CodeId, c => c.Name),
            codes.Where(c => c.GroupName == ActionGroup).Select(c => c.CodeId).ToHashSet(),
            SurveySectionLayout.From(templates))
        {
            Settings = infos.Where(q => q.Settings is not null)
                .ToDictionary(q => q.QuestionId, q => QuestionSettings.Parse(q.Settings))
        };
    }

    private static SurveyFieldRuleBranchInputDto ToInput(SurveyFieldRuleBranch branch)
    {
        return new SurveyFieldRuleBranchInputDto
        {
            Type = branch.BranchType,
            SectionId = branch.SectionId,
            Ending = SurveyRuleEndings.Parse(branch.EndingJson)
        };
    }

    private static SurveyFieldRuleEffectInputDto ToInput(SurveyFieldRuleEffect effect)
    {
        return new SurveyFieldRuleEffectInputDto
        {
            Type = effect.EffectType,
            QuestionId = effect.QuestionId,
            ResponseId = effect.ResponseId,
            Value = effect.Value
        };
    }

    private async Task<(IReadOnlyList<SurveyFieldRuleCondition> Conditions, IReadOnlyList<SurveyFieldRuleAction> Actions,
        IReadOnlyList<SurveyFieldRuleBranch> Branches, IReadOnlyList<SurveyFieldRuleEffect> Effects)> AddRowsAsync(
        int surveyFieldRuleId, SurveyFieldRuleChanges changes, CancellationToken cancellationToken)
    {
        List<SurveyFieldRuleCondition> conditions = [.. changes.NewConditions.Select(c => new SurveyFieldRuleCondition
        {
            SurveyFieldRuleId = surveyFieldRuleId,
            QuestionId = c.QuestionId,
            ComparisonOperatorId = c.ComparisonOperatorId,
            ResponseId = c.ResponseId,
            ResponseValue = c.ResponseValue
        })];
        List<SurveyFieldRuleAction> actions = [.. changes.NewActions.Select(a => new SurveyFieldRuleAction
        {
            SurveyFieldRuleId = surveyFieldRuleId,
            QuestionId = a.QuestionId,
            ActionId = a.ActionId
        })];

        if (conditions.Count > 0)
        {
            await conditionRepository.AddRangeAsync(conditions, cancellationToken).ConfigureAwait(false);
        }

        if (actions.Count > 0)
        {
            await actionRepository.AddRangeAsync(actions, cancellationToken).ConfigureAwait(false);
        }

        List<SurveyFieldRuleBranch> branches = [.. changes.NewBranches.Select(b => new SurveyFieldRuleBranch
        {
            SurveyFieldRuleId = surveyFieldRuleId,
            BranchType = b.Type,
            SectionId = b.SectionId,
            EndingJson = SurveyRuleEndings.Serialize(b.Ending)
        })];
        if (branches.Count > 0)
        {
            await branchRepository.AddRangeAsync(branches, cancellationToken).ConfigureAwait(false);
        }

        List<SurveyFieldRuleEffect> effects = [.. changes.NewEffects.Select(e => new SurveyFieldRuleEffect
        {
            SurveyFieldRuleId = surveyFieldRuleId,
            EffectType = e.Type,
            QuestionId = e.QuestionId,
            ResponseId = e.ResponseId,
            Value = e.Value
        })];
        if (effects.Count > 0)
        {
            await effectRepository.AddRangeAsync(effects, cancellationToken).ConfigureAwait(false);
        }

        return (conditions, actions, branches, effects);
    }

    /// <summary>Soft-deletes the rows, in batches: only a rule written by the legacy app can hold more than one batch.</summary>
    private async Task DeleteRowsAsync(
        IReadOnlyList<SurveyFieldRuleCondition> conditions,
        IReadOnlyList<SurveyFieldRuleAction> actions,
        IReadOnlyList<SurveyFieldRuleBranch> branches,
        IReadOnlyList<SurveyFieldRuleEffect> effects,
        CancellationToken cancellationToken)
    {
        foreach (var batch in conditions.Chunk(BatchLimits.MaxBatchSize))
        {
            await conditionRepository.DeleteRangeAsync(batch, cancellationToken).ConfigureAwait(false);
        }

        foreach (var batch in actions.Chunk(BatchLimits.MaxBatchSize))
        {
            await actionRepository.DeleteRangeAsync(batch, cancellationToken).ConfigureAwait(false);
        }

        if (branches.Count > 0)
        {
            await branchRepository.DeleteRangeAsync(branches, cancellationToken).ConfigureAwait(false);
        }

        if (effects.Count > 0)
        {
            await effectRepository.DeleteRangeAsync(effects, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The rules as DTOs, in the given order, with question and response names (deleted questions included).</summary>
    private async Task<IReadOnlyList<SurveyFieldRuleDto>> BuildAsync(
        IReadOnlyList<SurveyFieldRule> rules,
        IReadOnlyList<SurveyFieldRuleCondition> conditions,
        IReadOnlyList<SurveyFieldRuleAction> actions,
        IReadOnlyList<SurveyFieldRuleBranch> branches,
        IReadOnlyList<SurveyFieldRuleEffect> effects,
        CancellationToken cancellationToken)
    {
        int[] sectionIds = [.. branches.Select(b => b.SectionId).OfType<int>().Distinct()];
        var sections = sectionIds.Length == 0
            ? new Dictionary<int, string>()
            : (await sectionRepository.FindByIdsAsync(sectionIds, cancellationToken).ConfigureAwait(false))
                .ToDictionary(s => s.Id, s => s.Name);
        var branchesByRule = branches.ToLookup(b => b.SurveyFieldRuleId);
        int[] questionIds =
            [.. conditions.Select(c => c.QuestionId).Concat(actions.Select(a => a.QuestionId)).Concat(effects.Select(e => e.QuestionId)).Distinct()];
        var questions = (await surveyTemplateRepository.GetQuestionInfosAsync(questionIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(q => q.QuestionId, q => q.Name);
        int[] responseIds = [.. conditions.Select(c => c.ResponseId).Concat(effects.Select(e => e.ResponseId)).OfType<int>().Distinct()];
        var responses = (await responseRepository.FindByIdsAsync(responseIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id, r => r.Name);
        var conditionsByRule = conditions.ToLookup(c => c.SurveyFieldRuleId);
        var actionsByRule = actions.ToLookup(a => a.SurveyFieldRuleId);
        var effectsByRule = effects.ToLookup(e => e.SurveyFieldRuleId);

        return [.. rules.Select(rule => new SurveyFieldRuleDto
        {
            SurveyFieldRuleId = rule.Id,
            Name = rule.Name,
            LogicalOperatorId = rule.LogicalOperatorId,
            IsActive = rule.IsActive,
            Conditions = [.. conditionsByRule[rule.Id].Select(c => new SurveyFieldRuleConditionDto
            {
                SurveyFieldRuleConditionId = c.Id,
                QuestionId = c.QuestionId,
                QuestionName = questions.GetValueOrDefault(c.QuestionId, string.Empty),
                ComparisonOperatorId = c.ComparisonOperatorId,
                ResponseId = c.ResponseId,
                ResponseName = c.ResponseId is { } id ? responses.GetValueOrDefault(id, string.Empty) : null,
                ResponseValue = c.ResponseValue
            })],
            Actions = [.. actionsByRule[rule.Id].Select(a => new SurveyFieldRuleActionDto
            {
                SurveyFieldRuleActionId = a.Id,
                QuestionId = a.QuestionId,
                QuestionName = questions.GetValueOrDefault(a.QuestionId, string.Empty),
                ActionId = a.ActionId
            })],
            Branches = [.. branchesByRule[rule.Id].Select(b => new SurveyFieldRuleBranchDto
            {
                SurveyFieldRuleBranchId = b.Id,
                Type = b.BranchType,
                SectionId = b.SectionId,
                SectionName = b.SectionId is { } sectionId ? sections.GetValueOrDefault(sectionId, string.Empty) : null,
                Ending = SurveyRuleEndings.Parse(b.EndingJson)
            })],
            Effects = [.. effectsByRule[rule.Id].Select(e => new SurveyFieldRuleEffectDto
            {
                SurveyFieldRuleEffectId = e.Id,
                Type = e.EffectType,
                QuestionId = e.QuestionId,
                QuestionName = questions.GetValueOrDefault(e.QuestionId, string.Empty),
                ResponseId = e.ResponseId,
                ResponseName = e.ResponseId is { } id ? responses.GetValueOrDefault(id, string.Empty) : null,
                Value = e.Value
            })]
        })];
    }
}
