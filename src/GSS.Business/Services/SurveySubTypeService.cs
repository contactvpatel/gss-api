using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Base;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using Mapster;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Survey sub-type business rules: a name is unique within its survey type, the survey type exists, and a sub-type
/// with an active survey can't be deleted.
/// </summary>
public class SurveySubTypeService(
    ISurveySubTypeRepository surveySubTypeRepository,
    ILogger<SurveySubTypeService> logger)
    : EntityServiceBase<SurveySubType, SurveySubTypeDto, CreateSurveySubTypeDto, UpdateSurveySubTypeDto>(surveySubTypeRepository, logger),
        ISurveySubTypeService
{
    /// <inheritdoc />
    protected override string EntityName => "SurveySubType";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateSurveySubTypeDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.SurveyTypeId, d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(SurveySubType Current, UpdateSurveySubTypeDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // A null field keeps the current value, so the rules run on the values the row will have.
        return ValidateAsync(
            [.. updates.Select(u => (u.UpdateDto.SurveyTypeId ?? u.Current.SurveyTypeId, u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))],
            cancellationToken);
    }

    /// <summary>A sub-type used by an active survey can't be deleted (409). One query.</summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<SurveySubType> entities, CancellationToken cancellationToken)
    {
        var used = await surveySubTypeRepository.FindIdsWithActiveSurveysAsync([.. entities.Select(e => e.Id)], cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(used, "Survey Sub Types with active surveys can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveySubTypeDto>> GetByDepartmentsAsync(
        IReadOnlyList<int> departmentIds, int? surveyTypeId = null, CancellationToken cancellationToken = default)
    {
        var rows = await surveySubTypeRepository.GetByDepartmentsAsync(departmentIds, surveyTypeId, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<SurveySubTypeDto>>();
    }

    /// <inheritdoc />
    public Task<bool> IsSurveyTypeInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return surveySubTypeRepository.IsSurveyTypeInDepartmentsAsync(surveyTypeId, departmentIds, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int surveySubTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return surveySubTypeRepository.IsInDepartmentsAsync(surveySubTypeId, departmentIds, cancellationToken);
    }

    /// <summary>
    /// The rules of a write: every survey type is active (one query), and no (survey type, name) pair repeats in the
    /// request or matches another active sub-type (one query per distinct pair; the service exposes single writes only).
    /// </summary>
    private async Task<RuleViolation?> ValidateAsync(IReadOnlyList<(int SurveyTypeId, string Name, int ExcludeId)> rows, CancellationToken cancellationToken)
    {
        int[] surveyTypeIds = [.. rows.Select(r => r.SurveyTypeId).Distinct()];
        var active = await surveySubTypeRepository.FindActiveSurveyTypeIdsAsync(surveyTypeIds, cancellationToken).ConfigureAwait(false);
        int[] missing = [.. surveyTypeIds.Except(active)];
        if (missing.Length > 0)
        {
            return RuleViolation.Invalid($"Survey type {string.Join(", ", missing)} does not exist.");
        }

        var seen = new HashSet<(int, string)>();
        foreach (var (surveyTypeId, name, excludeId) in rows)
        {
            if (!seen.Add((surveyTypeId, name.ToUpperInvariant())))
            {
                return RuleViolation.Conflict($"Survey Sub Type '{name}' appears more than once for this Survey Type.");
            }

            if (await surveySubTypeRepository.NameExistsAsync(name, surveyTypeId, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Survey Sub Type '{name}' already exists for this Survey Type.");
            }
        }

        return null;
    }
}
