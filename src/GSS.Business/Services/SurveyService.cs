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
/// Survey basic information rules: the sub-type belongs to the survey's department, the codes exist, and a survey with
/// questions or coverage keeps its department. A referenced value is checked only when it is new or changed, so a
/// legacy survey whose values were retired stays editable. An assigned or answered survey keeps its assignment type,
/// an answered one its anonymity, and neither, nor a published one, can be deleted.
/// </summary>
public class SurveyService(
    ISurveyRepository surveyRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyService> logger)
    : EntityServiceBase<Survey, SurveyDto, CreateSurveyDto, UpdateSurveyDto>(surveyRepository, logger),
        ISurveyService
{
    private const string AssignmentTypeGroup = "SurveyAssignmentTypeId";
    private const string AnonymousTypeGroup = "SurveyAnonymousTypeId";

    /// <inheritdoc />
    protected override string EntityName => "Survey";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateSurveyDto> createDtos, CancellationToken cancellationToken)
    {
        return CheckReferencesAsync(
            [.. createDtos.Select(d => (d.SurveySubTypeId, d.DepartmentId))],
            [.. createDtos.Select(d => d.SurveyAssignmentTypeId)],
            [.. createDtos.Select(d => d.SurveyAnonymousTypeId)],
            cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(Survey Current, UpdateSurveyDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        List<(int SubTypeId, int DepartmentId)> subTypes = [];
        List<int> assignmentTypes = [];
        List<int> anonymousTypes = [];
        List<int> moved = [];
        List<int> reassigned = [];
        List<int> reanonymised = [];
        foreach (var (current, dto) in updates)
        {
            int departmentId = dto.DepartmentId ?? current.DepartmentId;
            int subTypeId = dto.SurveySubTypeId ?? current.SurveySubTypeId;
            bool departmentChanged = departmentId != current.DepartmentId;
            if (departmentChanged)
            {
                moved.Add(current.Id);
            }

            if (departmentChanged || subTypeId != current.SurveySubTypeId)
            {
                subTypes.Add((subTypeId, departmentId));
            }

            if (dto.SurveyAssignmentTypeId is { } assignment && assignment != current.SurveyAssignmentTypeId)
            {
                assignmentTypes.Add(assignment);
                reassigned.Add(current.Id);
            }

            if (dto.SurveyAnonymousTypeId is { } anonymous && anonymous != current.SurveyAnonymousTypeId)
            {
                anonymousTypes.Add(anonymous);
                reanonymised.Add(current.Id);
            }
        }

        if (moved.Count > 0)
        {
            var withQuestions = await surveyRepository.FindIdsWithActiveQuestionsAsync(moved, cancellationToken).ConfigureAwait(false);
            if (RuleViolation.ConflictIfAny(withQuestions, "A Survey with questions can't move to another Department.") is { } conflict)
            {
                return conflict;
            }

            // Coverage rows name places of the department's division.
            var covered = await surveyRepository.FindIdsWithCoverageAsync(moved, cancellationToken).ConfigureAwait(false);
            if (RuleViolation.ConflictIfAny(covered, "Remove the survey's coverage before changing the Department.") is { } blocked)
            {
                return blocked;
            }
        }

        if (reassigned.Count > 0 || reanonymised.Count > 0)
        {
            // Assignments follow the assignment type, and a collected answer was given named or anonymously.
            var activity = await surveyRepository
                .GetActivityAsync([.. reassigned.Union(reanonymised)], cancellationToken)
                .ConfigureAwait(false);
            if (activity.Any(a => reassigned.Contains(a.SurveyId) && (a.IsAssigned || a.IsAnswered)))
            {
                return RuleViolation.Conflict("The assignment type of an assigned or answered Survey can't be changed.");
            }

            if (activity.Any(a => reanonymised.Contains(a.SurveyId) && a.IsAnswered))
            {
                return RuleViolation.Conflict("The anonymity of a Survey with collected answers can't be changed.");
            }
        }

        return await CheckReferencesAsync(subTypes, assignmentTypes, anonymousTypes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A survey with collected answers or assignments can't be deleted (409): the exports refuse a deleted survey. Nor
    /// can a published one, until it is unpublished.
    /// </summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<Survey> entities, CancellationToken cancellationToken)
    {
        var activity = await surveyRepository
            .GetActivityAsync([.. entities.Select(e => e.Id)], cancellationToken)
            .ConfigureAwait(false);
        if (activity.Any(a => a.IsAnswered))
        {
            return RuleViolation.Conflict("Surveys with collected answers can't be deleted.");
        }

        if (activity.Any(a => a.IsAssigned))
        {
            return RuleViolation.Conflict("Assigned Surveys can't be deleted.");
        }

        return entities.Any(e => e.IsActive) ? RuleViolation.Conflict("Unpublish the Survey before deleting it.") : null;
    }

    /// <summary>A new survey is an inactive, single-language draft.</summary>
    protected override void OnCreating(Survey entity, CreateSurveyDto createDto)
    {
        entity.IsActive = false;
        entity.EnableMultiLanguage = false;
        entity.PrimaryLanguageId = null;
    }

    /// <inheritdoc />
    public Task<Result<SurveyDto>> UpdateBasicInfoAsync(
        int surveyId, UpdateSurveyDto updateDto, CancellationToken cancellationToken = default)
    {
        // The checks read the survey's questions and coverage, which others add under the same lock.
        return unitOfWork.ExecuteInTransactionAsync(
            async ct => await surveyRepository.LockAsync(surveyId, ct).ConfigureAwait(false)
                ? await UpdateAsync(surveyId, updateDto, ct).ConfigureAwait(false)
                : Result<SurveyDto>.NotFound(),
            Logger,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<int>> DeleteUnderLockAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        // Publishing and assigning write under the same lock. A deleted survey has no row to lock, and DeleteAsync
        // tells "already deleted" from "never existed".
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await surveyRepository.LockAsync(surveyId, ct).ConfigureAwait(false);
                return await DeleteAsync(surveyId, ct).ConfigureAwait(false);
            },
            Logger,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<SurveyActivityDto>> GetActivityAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<SurveyActivityDto>.NotFound();
        }

        var activity = (await surveyRepository.GetActivityAsync([surveyId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(a => a.SurveyId == surveyId);
        return Result<SurveyActivityDto>.Success(new SurveyActivityDto
        {
            IsAssigned = activity?.IsAssigned ?? false,
            HasAnswers = activity?.IsAnswered ?? false
        });
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var rows = await surveyRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<SurveyDto>>();
    }

    /// <inheritdoc />
    public async Task<Result<SurveyDto>> GetDetailAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return survey is null ? Result<SurveyDto>.NotFound() : Result<SurveyDto>.Success(survey.Adapt<SurveyDto>());
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int surveyId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return surveyRepository.IsInDepartmentsAsync(surveyId, departmentIds, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<SurveyLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        var byGroup = codes.ToLookup(c => c.GroupName, StringComparer.OrdinalIgnoreCase);

        IReadOnlyList<SurveyCodeDto> Group(string name)
        {
            return [.. byGroup[name].Select(c => new SurveyCodeDto { CodeId = c.CodeId, Name = c.Name, DisplayOrder = c.DisplayOrder })];
        }

        return new SurveyLookupsDto
        {
            AssignmentTypes = Group(AssignmentTypeGroup),
            AnonymousTypes = Group(AnonymousTypeGroup),
            Languages = Group("PrimaryLanguageId"),
            FrequencyTypes = Group("SurveyFrequencyTypeId"),
            OwnerTypes = Group("SurveyOwnerTypeId"),
            Actions = Group("ActionId"),
            LogicalOperators = Group("LogicalOperatorId"),
            ComparisonOperators = Group("ComparisonOperatorId")
        };
    }

    /// <summary>Each sub-type is active under its department, and each code is an active one of its group. At most one query each.</summary>
    private async Task<RuleViolation?> CheckReferencesAsync(
        IReadOnlyList<(int SubTypeId, int DepartmentId)> subTypes,
        IReadOnlyList<int> assignmentTypes,
        IReadOnlyList<int> anonymousTypes,
        CancellationToken cancellationToken)
    {
        if (subTypes.Count > 0)
        {
            var owners = await surveyRepository
                .FindActiveSubTypeOwnersAsync([.. subTypes.Select(s => s.SubTypeId).Distinct()], cancellationToken)
                .ConfigureAwait(false);
            var known = owners.Select(o => (o.SurveySubTypeId, o.DepartmentId)).ToHashSet();
            foreach (var (subTypeId, departmentId) in subTypes)
            {
                if (!known.Contains((subTypeId, departmentId)))
                {
                    return RuleViolation.Invalid($"Survey sub-type {subTypeId} does not exist in department {departmentId}.");
                }
            }
        }

        if (assignmentTypes.Count == 0 && anonymousTypes.Count == 0)
        {
            return null;
        }

        var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        var valid = codes.Select(c => (c.GroupName, c.CodeId)).ToHashSet();
        foreach (int id in assignmentTypes)
        {
            if (!valid.Contains((AssignmentTypeGroup, id)))
            {
                return RuleViolation.Invalid($"Assignment type {id} does not exist.");
            }
        }

        foreach (int id in anonymousTypes)
        {
            if (!valid.Contains((AnonymousTypeGroup, id)))
            {
                return RuleViolation.Invalid($"Anonymity option {id} does not exist.");
            }
        }

        return null;
    }
}
