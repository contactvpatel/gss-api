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
/// Response business rules: a name is unique within its department, a response linked to an active question can't be
/// deleted, and one that surveys use keeps its name and department.
/// </summary>
public class ResponseService(
    IResponseRepository responseRepository,
    ILogger<ResponseService> logger)
    : EntityServiceBase<Response, ResponseDto, CreateResponseDto, UpdateResponseDto>(responseRepository, logger),
        IResponseService
{
    /// <inheritdoc />
    protected override string EntityName => "Response";

    /// <inheritdoc />
    protected override Task<RuleViolation?> ValidateCreateAsync(IReadOnlyList<CreateResponseDto> createDtos, CancellationToken cancellationToken)
    {
        return ValidateAsync([.. createDtos.Select(d => (d.DepartmentId, d.Name, ExcludeId: 0))], cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(Response Current, UpdateResponseDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // Collected answers hold a response's ID, so they read as whatever its text says now; in another department it
        // drops off its questions. Translations stay open: exports read the text only.
        int[] changed =
        [
            .. updates
                .Where(u => (u.UpdateDto.Name is { } name && !string.Equals(name, u.Current.Name, StringComparison.Ordinal))
                    || (u.UpdateDto.DepartmentId is { } department && department != u.Current.DepartmentId))
                .Select(u => u.Current.Id)
        ];
        if (changed.Length > 0
            && (await responseRepository.GetSurveyUsagesAsync(changed, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return RuleViolation.Conflict("The name and Department of a Response used by Surveys can't be changed.");
        }

        // A question offers only its own department's responses, so a response that active questions offer stays put.
        int[] moved =
        [
            .. updates
                .Where(u => u.UpdateDto.DepartmentId is { } department && department != u.Current.DepartmentId)
                .Select(u => u.Current.Id)
        ];
        if (moved.Length > 0
            && (await responseRepository.FindIdsWithActiveQuestionsAsync(moved, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return RuleViolation.Conflict("The Department of a Response that active Questions offer can't be changed.");
        }

        // A null field keeps the current value, so the rules run on the values the row will have.
        return await ValidateAsync(
            [.. updates.Select(u => (u.UpdateDto.DepartmentId ?? u.Current.DepartmentId, u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A response linked to an active question can't be deleted (409), nor one that surveys use: exports show a deleted
    /// response's ID in place of its text. One query each.
    /// </summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<Response> entities, CancellationToken cancellationToken)
    {
        int[] ids = [.. entities.Select(e => e.Id)];
        var linked = await responseRepository.FindIdsWithActiveQuestionsAsync(ids, cancellationToken).ConfigureAwait(false);
        if (RuleViolation.ConflictIfAny(linked, "Responses used by active Questions can't be deleted.") is { } conflict)
        {
            return conflict;
        }

        var usages = await responseRepository.GetSurveyUsagesAsync(ids, cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny([.. usages.Select(u => u.UsedId).Distinct()], "Responses used by Surveys can't be deleted.");
    }

    /// <inheritdoc />
    public async Task<UsingSurveysDto> GetSurveysAsync(
        int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        var usages = await responseRepository.GetSurveyUsagesAsync([responseId], cancellationToken).ConfigureAwait(false);
        return SurveyUsages.ForCaller(usages, departmentIds);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResponseDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        var rows = await responseRepository.GetByDepartmentsAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return rows.Adapt<IReadOnlyList<ResponseDto>>();
    }

    /// <inheritdoc />
    public Task<bool> IsInDepartmentsAsync(int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        return responseRepository.IsInDepartmentsAsync(responseId, departmentIds, cancellationToken);
    }

    /// <summary>
    /// The rules of a write: no (department, name) pair repeats in the request or matches another active response
    /// (one query per distinct pair).
    /// </summary>
    private async Task<RuleViolation?> ValidateAsync(IReadOnlyList<(int DepartmentId, string Name, int ExcludeId)> rows, CancellationToken cancellationToken)
    {
        var seen = new HashSet<(int, string)>();
        foreach (var (departmentId, name, excludeId) in rows)
        {
            if (!seen.Add((departmentId, name.ToUpperInvariant())))
            {
                return RuleViolation.Conflict($"Response '{name}' appears more than once for this Department.");
            }

            if (await responseRepository.NameExistsAsync(name, departmentId, excludeId, cancellationToken).ConfigureAwait(false))
            {
                return RuleViolation.Conflict($"Response '{name}' already exists for this Department.");
            }
        }

        return null;
    }
}
