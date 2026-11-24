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
/// Survey type business rules: a name is unique within its department, and a survey type with active sub-types
/// can't be deleted.
/// </summary>
public class SurveyTypeService(
    ISurveyTypeRepository surveyTypeRepository,
    ILogger<SurveyTypeService> logger)
    : EntityServiceBase<SurveyType, SurveyTypeDto, CreateSurveyTypeDto, UpdateSurveyTypeDto>(surveyTypeRepository, logger),
        ISurveyTypeService
{
    /// <inheritdoc />
    protected override string EntityName => "SurveyType";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateSurveyTypeDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.DepartmentId, d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(SurveyType Current, UpdateSurveyTypeDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // A null field keeps the current value, so the rules run on the values the row will have.
        return ValidateAsync(
            [.. updates.Select(u => (u.UpdateDto.DepartmentId ?? u.Current.DepartmentId, u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))],
            cancellationToken);
    }

    /// <summary>A survey type with active sub-types can't be deleted (409). One query.</summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<SurveyType> entities, CancellationToken cancellationToken)
    {
        var used = await surveyTypeRepository.FindIdsWithActiveSubTypesAsync([.. entities.Select(e => e.Id)], cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(used, "Survey Types with active Survey Sub Types can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyTypeDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var rows = await surveyTypeRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<SurveyTypeDto>>();
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return surveyTypeRepository.IsInDepartmentsAsync(surveyTypeId, departmentIds, cancellationToken);
    }

    /// <summary>
    /// The rules of a write: no (department, name) pair repeats in the request or matches another active survey type
    /// (one query per distinct pair).
    /// </summary>
    private async Task<RuleViolation?> ValidateAsync(IReadOnlyList<(int DepartmentId, string Name, int ExcludeId)> rows, CancellationToken cancellationToken)
    {
        var seen = new HashSet<(int, string)>();
        foreach (var (departmentId, name, excludeId) in rows)
        {
            if (!seen.Add((departmentId, name.ToUpperInvariant())))
            {
                return RuleViolation.Conflict($"Survey Type '{name}' appears more than once for this Department.");
            }

            if (await surveyTypeRepository.NameExistsAsync(name, departmentId, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Survey Type '{name}' already exists for this Department.");
            }
        }

        return null;
    }
}
