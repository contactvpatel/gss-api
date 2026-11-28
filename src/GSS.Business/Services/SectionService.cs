using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Base;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using Mapster;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// Section business rules: a name is unique within its department, a section surveys use stays in their department,
/// and one with active survey templates can't be deleted.
/// </summary>
public class SectionService(
    ISectionRepository sectionRepository,
    ILogger<SectionService> logger)
    : EntityServiceBase<Section, SectionDto, CreateSectionDto, UpdateSectionDto>(sectionRepository, logger),
        ISectionService
{
    /// <inheritdoc />
    protected override string EntityName => "Section";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateSectionDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.DepartmentId, d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(Section Current, UpdateSectionDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        (int, int)[] moves =
        [
            .. updates
                .Where(u => u.UpdateDto.DepartmentId is { } department && department != u.Current.DepartmentId)
                .Select(u => (u.Current.Id, u.UpdateDto.DepartmentId!.Value))
        ];
        if (await SurveyUsages.WouldLeaveBehindAsync(moves, sectionRepository.GetSurveyUsagesAsync, cancellationToken).ConfigureAwait(false))
        {
            return RuleViolation.Conflict("The Department of a Section that surveys use can't be changed.");
        }

        // A null field keeps the current value, so the rules run on the values the row will have.
        return await ValidateAsync(
            [.. updates.Select(u => (u.UpdateDto.DepartmentId ?? u.Current.DepartmentId, u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A section with active survey templates can't be deleted (409). One query.</summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<Section> entities, CancellationToken cancellationToken)
    {
        var used = await sectionRepository.FindIdsWithActiveSurveyTemplatesAsync([.. entities.Select(e => e.Id)], cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(used, "Sections with active Survey Templates can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SectionDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var rows = await sectionRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<SectionDto>>();
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return sectionRepository.IsInDepartmentsAsync(sectionId, departmentIds, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<UsingSurveysDto> GetSurveysAsync(
        int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        var usages = await sectionRepository.GetSurveyUsagesAsync([sectionId], cancellationToken).ConfigureAwait(false);
        return SurveyUsages.ForCaller(usages, departmentIds);
    }

    /// <summary>
    /// The rules of a write: no (department, name) pair repeats in the request or matches another active section
    /// (one query per distinct pair).
    /// </summary>
    private async Task<RuleViolation?> ValidateAsync(IReadOnlyList<(int DepartmentId, string Name, int ExcludeId)> rows, CancellationToken cancellationToken)
    {
        var seen = new HashSet<(int, string)>();
        foreach (var (departmentId, name, excludeId) in rows)
        {
            if (!seen.Add((departmentId, name.ToUpperInvariant())))
            {
                return RuleViolation.Conflict($"Section '{name}' appears more than once for this Department.");
            }

            if (await sectionRepository.NameExistsAsync(name, departmentId, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Section '{name}' already exists for this Department.");
            }
        }

        return null;
    }
}
