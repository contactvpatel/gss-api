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
/// Response business rules: a name is unique within its department, and a response linked to an active question can't be deleted.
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
    protected override Task<RuleViolation?> ValidateUpdateAsync(
        IReadOnlyList<(Response Current, UpdateResponseDto UpdateDto)> updates,
        CancellationToken cancellationToken)
    {
        // A null field keeps the current value, so the rules run on the values the row will have.
        return ValidateAsync(
            [.. updates.Select(u => (u.UpdateDto.DepartmentId ?? u.Current.DepartmentId, u.UpdateDto.Name ?? u.Current.Name, ExcludeId: u.Current.Id))],
            cancellationToken);
    }

    /// <summary>A response linked to an active question can't be deleted (409). One query.</summary>
    protected override async Task<RuleViolation?> ValidateDeleteAsync(IReadOnlyList<Response> entities, CancellationToken cancellationToken)
    {
        var used = await responseRepository.FindIdsWithActiveQuestionsAsync([.. entities.Select(e => e.Id)], cancellationToken).ConfigureAwait(false);
        return RuleViolation.ConflictIfAny(used, "Responses used by active Questions can't be deleted.");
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
