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
/// A survey's wizard progress, read from its tables, and publishing. The schedule, owner and coverage steps apply to a
/// Karyakar Report only. Publish and unpublish lock the survey first, so the checks and the change see the same rows.
/// </summary>
public class SurveyProgressService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository surveyTemplateRepository,
    ISurveyFieldRuleRepository ruleRepository,
    ISurveyFieldRuleConditionRepository conditionRepository,
    ISurveyFieldRuleActionRepository actionRepository,
    ISurveyFieldRuleBranchRepository branchRepository,
    ISurveyFieldRuleEffectRepository effectRepository,
    ISurveyDesignRepository designRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyProgressService> logger)
    : ISurveyProgressService
{
    private const string Complete = "complete";
    private const string Incomplete = "incomplete";
    private const string Optional = "optional";

    /// <inheritdoc />
    public async Task<Result<SurveyProgressDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return survey is null
            ? Result<SurveyProgressDto>.NotFound()
            : Result<SurveyProgressDto>.Success(await CheckAsync(survey, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public Task<Result<int>> PublishAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return SetActiveAsync(surveyId, active: true, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<int>> UnpublishAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        return SetActiveAsync(surveyId, active: false, cancellationToken);
    }

    private async Task<Result<int>> SetActiveAsync(int surveyId, bool active, CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var survey = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (survey is null)
                {
                    return Result<int>.NotFound();
                }

                if (survey.IsActive == active)
                {
                    return Result<int>.Success(surveyId);
                }

                if (active)
                {
                    var progress = await CheckAsync(survey, ct).ConfigureAwait(false);
                    if (!progress.CanPublish)
                    {
                        var blocking = progress.Steps.Where(s => s.BlocksPublishing).SelectMany(s => s.Issues);
                        return Result<int>.Conflict($"The survey can't be published: {string.Join(" ", blocking)}");
                    }
                }

                survey.IsActive = active;
                if (!await surveyRepository.UpdateActiveAsync(survey, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                logger.LogInformation("Survey {SurveyId} active changed to {IsActive}", surveyId, active);
                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Every step of the survey, with a fixed number of queries.</summary>
    private async Task<SurveyProgressDto> CheckAsync(Survey survey, CancellationToken cancellationToken)
    {
        var owners = await surveyRepository
            .FindActiveSubTypeOwnersAsync([survey.SurveySubTypeId], cancellationToken)
            .ConfigureAwait(false);
        bool subTypeActive = owners.Any(o => o.SurveySubTypeId == survey.SurveySubTypeId && o.DepartmentId == survey.DepartmentId);

        var templates = await surveyTemplateRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false);
        int[] questionIds = [.. templates.Select(t => t.QuestionId).Distinct()];
        var options = (await surveyTemplateRepository.GetQuestionOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false))
            .ToLookup(o => o.QuestionId, o => o.ResponseId);
        var questionIssues = await CheckQuestionsAsync(templates, options, cancellationToken).ConfigureAwait(false);
        var rules = await ruleRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false);
        var ruleIssues = await CheckRulesAsync(rules, templates, options, cancellationToken).ConfigureAwait(false);

        var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        SurveyStepCounts? counts = SurveyReport.IsKaryakar(survey, codes)
            ? await surveyRepository.GetStepCountsAsync(survey.Id, cancellationToken).ConfigureAwait(false)
            : null;

        bool designSaved = await designRepository.GetBySurveyAsync(survey.Id, cancellationToken).ConfigureAwait(false) is not null;

        SurveyStepDto[] steps =
        [
            Step("basicInfo", Issue(!subTypeActive, "The survey sub-type is no longer active in the survey's department.")),
            Step("questions", questionIssues),
            Step("rules", ruleIssues, nothingToDo: rules.Count == 0),
            Step(
                "languages",
                Issue(survey.EnableMultiLanguage && survey.PrimaryLanguageId is null, "Multi-language is on without a primary language."),
                nothingToDo: !survey.EnableMultiLanguage),
            ReportStep("schedule", counts, c => c.Schedules == 0, "The survey has no schedule."),
            ReportStep("owners", counts, c => c.PrimaryOwners != 1, "The survey needs exactly one primary owner."),
            ReportStep("coverage", counts, c => c.CoverageRows == 0, "The survey has no coverage."),
            DesignStep(designSaved)
        ];

        return new SurveyProgressDto
        {
            CanPublish = steps.Where(s => s.BlocksPublishing).All(s => s.Issues.Count == 0),
            IsActive = survey.IsActive,
            Steps = steps
        };
    }

    /// <summary>There is a question, and each one answered by choosing has something to choose.</summary>
    private async Task<IReadOnlyList<string>> CheckQuestionsAsync(
        IReadOnlyList<SurveyTemplate> templates, ILookup<int, int> options, CancellationToken cancellationToken)
    {
        if (templates.Count == 0)
        {
            return ["The survey has no questions."];
        }

        int[] questionIds = [.. templates.OrderBy(t => t.QuestionOrder).ThenBy(t => t.Id).Select(t => t.QuestionId).Distinct()];
        var questions = (await surveyTemplateRepository.GetQuestionInfosAsync(questionIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(q => q.QuestionId);

        return
        [
            .. questionIds
                .Where(id => !options[id].Any()
                    && questions.TryGetValue(id, out var question)
                    && QuestionResponseService.OptionTypeNames.Contains(question.QuestionTypeName, StringComparer.OrdinalIgnoreCase))
                .Select(id => $"Question '{questions[id].Name}' has no responses.")
        ];
    }

    /// <summary>
    /// Per rule that is switched on: a missing condition or action (a question, a branch or an effect), a row on a question
    /// that is not on the survey, a condition or a set value on a response its question no longer offers, a branch on a section no question of
    /// the survey is in, and a go-to section that no longer comes after the rule's questions (the questions were moved).
    /// A rule switched off shows or hides nothing, so it blocks nothing.
    /// </summary>
    private async Task<IReadOnlyList<string>> CheckRulesAsync(
        IReadOnlyList<SurveyFieldRule> rules,
        IReadOnlyList<SurveyTemplate> templates,
        ILookup<int, int> options,
        CancellationToken cancellationToken)
    {
        rules = [.. rules.Where(r => r.IsActive)];
        if (rules.Count == 0)
        {
            return [];
        }

        int[] ruleIds = [.. rules.Select(r => r.Id)];
        var conditions = (await conditionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false))
            .ToLookup(c => c.SurveyFieldRuleId);
        var actions = (await actionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false))
            .ToLookup(a => a.SurveyFieldRuleId, a => a.QuestionId);
        var branches = (await branchRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false))
            .ToLookup(b => b.SurveyFieldRuleId);
        var effects = (await effectRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false))
            .ToLookup(e => e.SurveyFieldRuleId);
        var onSurvey = templates.Select(t => t.QuestionId).ToHashSet();
        var layout = SurveySectionLayout.From(templates);

        List<string> issues = [];
        foreach (var rule in rules)
        {
            if (!conditions[rule.Id].Any())
            {
                issues.Add($"Rule '{rule.Name}' has no condition.");
            }

            if (!actions[rule.Id].Any() && !branches[rule.Id].Any() && !effects[rule.Id].Any())
            {
                issues.Add($"Rule '{rule.Name}' has no action.");
            }

            if (branches[rule.Id].Any(b => b.SectionId is { } sectionId && !layout.HasSection(sectionId)))
            {
                issues.Add($"Rule '{rule.Name}' uses a section that is not on the survey.");
            }

            var sources = conditions[rule.Id].Select(c => c.QuestionId).ToList();
            if (branches[rule.Id].Any(b => b.BranchType == SurveyRuleBranchTypes.GoToSection && b.SectionId is { } sectionId
                    && layout.HasSection(sectionId) && !layout.ComesAfter(sectionId, sources)))
            {
                issues.Add($"Rule '{rule.Name}' goes to a section that does not come after its questions.");
            }

            if (conditions[rule.Id].Select(c => c.QuestionId).Concat(actions[rule.Id]).Concat(effects[rule.Id].Select(e => e.QuestionId))
                    .Any(questionId => !onSurvey.Contains(questionId)))
            {
                issues.Add($"Rule '{rule.Name}' uses a question that is not on the survey.");
            }

            var answered = conditions[rule.Id].Select(c => (c.QuestionId, c.ResponseId))
                .Concat(effects[rule.Id].Select(e => (e.QuestionId, e.ResponseId)));
            if (answered.Any(row => row.ResponseId is { } responseId
                    && onSurvey.Contains(row.QuestionId) && !options[row.QuestionId].Contains(responseId)))
            {
                issues.Add($"Rule '{rule.Name}' uses a response that its question no longer offers.");
            }
        }

        return issues;
    }

    private static string[] Issue(bool present, string text)
    {
        return present ? [text] : [];
    }

    /// <summary>A step every survey has; an issue in it blocks publishing.</summary>
    private static SurveyStepDto Step(string key, IReadOnlyList<string> issues, bool nothingToDo = false)
    {
        return new SurveyStepDto
        {
            Key = key,
            Applicable = true,
            BlocksPublishing = true,
            Status = issues.Count > 0 ? Incomplete : nothingToDo ? Optional : Complete,
            Issues = issues
        };
    }

    /// <summary>The look of the survey: every survey has it, and it never blocks publishing (an unsaved design is the default one).</summary>
    private static SurveyStepDto DesignStep(bool saved)
    {
        return new SurveyStepDto
        {
            Key = "design",
            Applicable = true,
            BlocksPublishing = false,
            Status = saved ? Complete : Optional,
            Issues = []
        };
    }

    /// <summary>A Karyakar Report step, which blocks publishing when it applies: not when <paramref name="counts"/> is null.</summary>
    private static SurveyStepDto ReportStep(
        string key, SurveyStepCounts? counts, Func<SurveyStepCounts, bool> isMissing, string text)
    {
        string[] issues = Issue(counts is not null && isMissing(counts), text);
        return new SurveyStepDto
        {
            Key = key,
            Applicable = counts is not null,
            BlocksPublishing = counts is not null,
            Status = counts is null ? Optional : issues.Length > 0 ? Incomplete : Complete,
            Issues = issues
        };
    }
}
