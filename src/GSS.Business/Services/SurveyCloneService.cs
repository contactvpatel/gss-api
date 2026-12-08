using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Mapster;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Copies a survey in one transaction, with the source locked: the survey as an inactive draft, its questions,
/// validations, field rules, first schedule, owners, coverage and design. Stored values are copied without new validation, so
/// any legacy survey can be copied.
/// </summary>
public class SurveyCloneService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository templateRepository,
    ISurveyTemplateRegularExpressionRepository validationRepository,
    ISurveyFieldRuleRepository ruleRepository,
    ISurveyFieldRuleConditionRepository conditionRepository,
    ISurveyFieldRuleActionRepository actionRepository,
    ISurveyFieldRuleBranchRepository branchRepository,
    ISurveyFieldRuleEffectRepository effectRepository,
    ISurveyScheduleRepository scheduleRepository,
    ISurveyOwnerRepository ownerRepository,
    ISurveyEntityRepository entityRepository,
    ISurveyDesignRepository designRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyCloneService> logger)
    : ISurveyCloneService
{
    /// <inheritdoc />
    public async Task<Result<SurveyDto>> CloneAsync(
        int surveyId, CloneSurveyDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var source = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (source is null)
                {
                    return Result<SurveyDto>.NotFound();
                }

                var clone = await surveyRepository.AddAsync(Copy(source, dto.Name), ct).ConfigureAwait(false);
                await CopyQuestionsAsync(surveyId, clone.Id, ct).ConfigureAwait(false);
                await CopyRulesAsync(surveyId, clone.Id, ct).ConfigureAwait(false);
                await CopyReportStepsAsync(surveyId, clone.Id, ct).ConfigureAwait(false);
                await CopyDesignAsync(surveyId, clone.Id, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} cloned as {CloneSurveyId}", surveyId, clone.Id);

                var detail = await surveyRepository.GetDetailAsync(clone.Id, ct).ConfigureAwait(false);
                return detail is null
                    ? Result<SurveyDto>.NotFound()
                    : Result<SurveyDto>.Success(detail.Adapt<SurveyDto>());
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyQuestionsAsync(int sourceId, int cloneId, CancellationToken cancellationToken)
    {
        var templates = await templateRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        if (templates.Count == 0)
        {
            return;
        }

        var copies = templates.ToDictionary(t => t.Id, t => new SurveyTemplate
        {
            SurveyId = cloneId,
            QuestionId = t.QuestionId,
            IsMandatory = t.IsMandatory,
            IsConditional = t.IsConditional,
            QuestionOrder = t.QuestionOrder,
            Remarks = t.Remarks,
            SectionId = t.SectionId,
            LayoutRow = t.LayoutRow
        });
        await templateRepository.AddInChunksAsync([.. copies.Values], cancellationToken).ConfigureAwait(false);

        var validations = await validationRepository
            .GetByTemplatesAsync([.. copies.Keys], cancellationToken)
            .ConfigureAwait(false);
        await validationRepository.AddInChunksAsync(
            [
                .. validations.Select(v => new SurveyTemplateRegularExpression
                {
                    SurveyTemplateId = copies[v.SurveyTemplateId].Id,
                    RegularExpressionId = v.RegularExpressionId,
                    ValidationMessage = v.ValidationMessage
                })
            ],
            cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyRulesAsync(int sourceId, int cloneId, CancellationToken cancellationToken)
    {
        var rules = await ruleRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        if (rules.Count == 0)
        {
            return;
        }

        var copies = rules.ToDictionary(r => r.Id, r => new SurveyFieldRule
        {
            SurveyId = cloneId,
            Name = r.Name,
            LogicalOperatorId = r.LogicalOperatorId,
            IsActive = r.IsActive
        });
        await ruleRepository.AddInChunksAsync([.. copies.Values], cancellationToken).ConfigureAwait(false);

        int[] ruleIds = [.. copies.Keys];
        var conditions = await conditionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        await conditionRepository.AddInChunksAsync(
            [
                .. conditions.Select(c => new SurveyFieldRuleCondition
                {
                    SurveyFieldRuleId = copies[c.SurveyFieldRuleId].Id,
                    QuestionId = c.QuestionId,
                    ComparisonOperatorId = c.ComparisonOperatorId,
                    ResponseId = c.ResponseId,
                    ResponseValue = c.ResponseValue
                })
            ],
            cancellationToken).ConfigureAwait(false);

        var actions = await actionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        await actionRepository.AddInChunksAsync(
            [
                .. actions.Select(a => new SurveyFieldRuleAction
                {
                    SurveyFieldRuleId = copies[a.SurveyFieldRuleId].Id,
                    ActionId = a.ActionId,
                    QuestionId = a.QuestionId
                })
            ],
            cancellationToken).ConfigureAwait(false);

        var branches = await branchRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        await branchRepository.AddInChunksAsync(
            [
                .. branches.Select(b => new SurveyFieldRuleBranch
                {
                    SurveyFieldRuleId = copies[b.SurveyFieldRuleId].Id,
                    BranchType = b.BranchType,
                    SectionId = b.SectionId,
                    EndingJson = b.EndingJson
                })
            ],
            cancellationToken).ConfigureAwait(false);

        var effects = await effectRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        await effectRepository.AddInChunksAsync(
            [
                .. effects.Select(e => new SurveyFieldRuleEffect
                {
                    SurveyFieldRuleId = copies[e.SurveyFieldRuleId].Id,
                    EffectType = e.EffectType,
                    QuestionId = e.QuestionId,
                    ResponseId = e.ResponseId,
                    Value = e.Value
                })
            ],
            cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyReportStepsAsync(int sourceId, int cloneId, CancellationToken cancellationToken)
    {
        // A survey has one schedule: the lowest ID where the legacy data holds more.
        var schedules = await scheduleRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        await scheduleRepository.AddInChunksAsync(
            [
                .. schedules.Take(1).Select(s => new SurveySchedule
                {
                    SurveyId = cloneId,
                    GeoLevelId = s.GeoLevelId,
                    StartDate = s.StartDate,
                    EndDate = s.EndDate,
                    SurveyFrequencyTypeId = s.SurveyFrequencyTypeId,
                    AllowOnDemandSurveyCreation = s.AllowOnDemandSurveyCreation
                })
            ],
            cancellationToken).ConfigureAwait(false);

        var owners = await ownerRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        await ownerRepository.AddInChunksAsync(
            [
                .. owners.Select(o => new SurveyOwner
                {
                    SurveyId = cloneId,
                    SurveyOwnerTypeId = o.SurveyOwnerTypeId,
                    RoleId = o.RoleId
                })
            ],
            cancellationToken).ConfigureAwait(false);

        var coverage = await entityRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        await entityRepository.AddInChunksAsync(
            [
                .. coverage.Select(e => new SurveyEntity
                {
                    SurveyId = cloneId,
                    GeoLevelId = e.GeoLevelId,
                    EntityTypeId = e.EntityTypeId,
                    EntityId = e.EntityId
                })
            ],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The same theme, overrides and thank-you page; the copy stays in the source's department, so the theme is still available to it.</summary>
    private async Task CopyDesignAsync(int sourceId, int cloneId, CancellationToken cancellationToken)
    {
        if (await designRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false) is not { } design)
        {
            return;
        }

        await designRepository.AddAsync(
            new SurveyDesign
            {
                SurveyId = cloneId,
                SurveyThemeId = design.SurveyThemeId,
                OverridesJson = design.OverridesJson,
                ThankYouJson = design.ThankYouJson
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static Survey Copy(Survey source, string name)
    {
        return new Survey
        {
            Name = name,
            Description = source.Description,
            SurveySubTypeId = source.SurveySubTypeId,
            DepartmentId = source.DepartmentId,
            SurveyAssignmentTypeId = source.SurveyAssignmentTypeId,
            SurveyAnonymousTypeId = source.SurveyAnonymousTypeId,
            IsActive = false,
            EnableMultiLanguage = source.EnableMultiLanguage,
            PrimaryLanguageId = source.PrimaryLanguageId,
            LanguageMetadata = source.LanguageMetadata,
            AllowDeletedQuestionResponseInDataDump = source.AllowDeletedQuestionResponseInDataDump,
            ShowSectionsAsSteps = source.ShowSectionsAsSteps,
            ShowQuestionsSideBySide = source.ShowQuestionsSideBySide
        };
    }
}
