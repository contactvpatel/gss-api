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
/// A Karyakar Report survey's owners: one primary and some secondary roles. A save keeps the rows it asks for again
/// and checks only new ones against the department, so an owner whose role has left the department can stay.
/// </summary>
public class SurveyOwnerService(
    ISurveyRepository surveyRepository,
    ISurveyOwnerRepository ownerRepository,
    IMisService misService,
    IUnitOfWork unitOfWork,
    ILogger<SurveyOwnerService> logger)
    : ISurveyOwnerService
{
    private const string OwnerTypeGroup = "SurveyOwnerTypeId";
    private const string TypesMissing = "Survey owner types are not configured.";

    /// <inheritdoc />
    public async Task<Result<SurveyOwnersDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<SurveyOwnersDto>.NotFound();
        }

        var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
        if (FindTypes(codes) is not var (primary, secondary))
        {
            return Result<SurveyOwnersDto>.Failure(TypesMissing);
        }

        var owners = await ownerRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return Result<SurveyOwnersDto>.Success(new SurveyOwnersDto
        {
            PrimaryRoleId = owners.FirstOrDefault(o => o.SurveyOwnerTypeId == primary)?.RoleId,
            SecondaryRoleIds = [.. owners.Where(o => o.SurveyOwnerTypeId == secondary).Select(o => o.RoleId).Distinct()]
        });
    }

    /// <inheritdoc />
    public async Task<Result<int>> SaveAsync(
        int surveyId, SaveSurveyOwnersDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var read = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            return Result<int>.NotFound();
        }

        int departmentId = read.DepartmentId;
        if (await misService.FindDivisionAsync(departmentId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<int>.Failure(SurveyDivision.UnknownDepartment);
        }

        var roles = await misService.GetRolesByDepartmentIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
        var departmentRoles = roles.Select(r => r.Id).ToHashSet();

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (survey, codes, violation) = await surveyRepository
                    .LockReportAsync(surveyId, departmentId, ct)
                    .ConfigureAwait(false);
                if (survey is null)
                {
                    return violation?.ToResult<int>() ?? Result<int>.NotFound();
                }

                if (FindTypes(codes) is not var (primary, secondary))
                {
                    return Result<int>.Failure(TypesMissing);
                }

                var removed = (await ownerRepository.GetBySurveyAsync(surveyId, ct).ConfigureAwait(false)).ToList();
                List<SurveyOwner> added = [];
                foreach (var (type, roleId) in dto.SecondaryRoleIds
                    .Select(id => (secondary, id))
                    .Prepend((primary, dto.PrimaryRoleId)))
                {
                    int kept = removed.FindIndex(o => o.SurveyOwnerTypeId == type && o.RoleId == roleId);
                    if (kept >= 0)
                    {
                        removed.RemoveAt(kept);
                        continue;
                    }

                    if (!departmentRoles.Contains(roleId))
                    {
                        return Result<int>.Failure($"Role {roleId} is not a role of the survey's department.");
                    }

                    added.Add(new SurveyOwner { SurveyId = surveyId, SurveyOwnerTypeId = type, RoleId = roleId });
                }

                if (removed.Count == 0 && added.Count == 0)
                {
                    return Result<int>.Success(surveyId);
                }

                if (removed.Count > 0)
                {
                    await ownerRepository.DeleteRangeAsync(removed, ct).ConfigureAwait(false);
                }

                if (added.Count > 0)
                {
                    await ownerRepository.AddRangeAsync(added, ct).ConfigureAwait(false);
                }

                logger.LogInformation("Survey {SurveyId} owners saved", surveyId);
                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    private static (int Primary, int Secondary)? FindTypes(IReadOnlyList<SurveyCode> codes)
    {
        int? Find(string name) => codes
            .FirstOrDefault(c => c.GroupName == OwnerTypeGroup && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
            ?.CodeId;

        return Find("Primary") is { } primary && Find("Secondary") is { } secondary ? (primary, secondary) : null;
    }
}
