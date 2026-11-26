using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Helpers;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Mapster;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Copies a survey in one transaction, with the source locked: the survey as an inactive draft, its questions,
/// validations, field rules, first schedule, owners and coverage. Stored values are copied without new validation, so
/// any legacy survey can be copied.
/// </summary>
public class SurveyCloneService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository templateRepository,
    ISurveyTemplateRegularExpressionRepository validationRepository,
    ISurveyFieldRuleRepository ruleRepository,
    ISurveyFieldRuleConditionRepository conditionRepository,
    ISurveyFieldRuleActionRepository actionRepository,
    ISurveyScheduleRepository scheduleRepository,
    ISurveyOwnerRepository ownerRepository,
    ISurveyEntityRepository entityRepository,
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
        await AddAllAsync(templateRepository, [.. copies.Values], cancellationToken).ConfigureAwait(false);

        var validations = await validationRepository
            .GetByTemplatesAsync([.. copies.Keys], cancellationToken)
            .ConfigureAwait(false);
        await AddAllAsync(
            validationRepository,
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
            LogicalOperatorId = r.LogicalOperatorId
        });
        await AddAllAsync(ruleRepository, [.. copies.Values], cancellationToken).ConfigureAwait(false);

        int[] ruleIds = [.. copies.Keys];
        var conditions = await conditionRepository.GetByRulesAsync(ruleIds, cancellationToken).ConfigureAwait(false);
        await AddAllAsync(
            conditionRepository,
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
        await AddAllAsync(
            actionRepository,
            [
                .. actions.Select(a => new SurveyFieldRuleAction
                {
                    SurveyFieldRuleId = copies[a.SurveyFieldRuleId].Id,
                    ActionId = a.ActionId,
                    QuestionId = a.QuestionId
                })
            ],
            cancellationToken).ConfigureAwait(false);
    }

    private async Task CopyReportStepsAsync(int sourceId, int cloneId, CancellationToken cancellationToken)
    {
        // A survey has one schedule: the lowest ID where the legacy data holds more.
        var schedules = await scheduleRepository.GetBySurveyAsync(sourceId, cancellationToken).ConfigureAwait(false);
        await AddAllAsync(
            scheduleRepository,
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
        await AddAllAsync(
            ownerRepository,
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
        await AddAllAsync(
            entityRepository,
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
            AllowDeletedQuestionResponseInDataDump = source.AllowDeletedQuestionResponseInDataDump
        };
    }

    // A legacy survey may hold more rows than one batch write takes.
    private static async Task AddAllAsync<TEntity>(
        IRepository<TEntity> repository, IReadOnlyList<TEntity> rows, CancellationToken cancellationToken)
        where TEntity : EntityBase
    {
        foreach (var chunk in rows.Chunk(BatchLimits.MaxBatchSize))
        {
            await repository.AddRangeAsync(chunk, cancellationToken).ConfigureAwait(false);
        }
    }
}
