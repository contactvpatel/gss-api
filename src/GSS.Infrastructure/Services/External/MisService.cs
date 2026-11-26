using System.Net;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Services.External;

/// <summary>
/// MIS HTTP client. App credentials are client defaults (set at registration); an upstream failure throws
/// <see cref="Core.Exceptions.ExternalServiceException"/>, never an empty result.
/// </summary>
public class MisService(
    HttpClient httpClient,
    IDapperTransactionManager transactionManager,
    IOptions<MisServiceOptions> options,
    ILogger<MisService> logger) : HttpServiceBase(httpClient, transactionManager, logger, nameof(MisService)), IMisService
{
    /// <summary>How many parent IDs go into one child entity request, so its query string stays short.</summary>
    private const int ParentsPerRequest = 100;
    private const int RolesPerRequest = 100;

    private MisServiceEndpoints Endpoint => options.Value.Endpoint;

    /// <inheritdoc />
    public Task<IReadOnlyList<MisGeoLevelModel>> GetGeoLevelsAsync(CancellationToken cancellationToken = default)
    {
        return GetListAsync<MisGeoLevelModel>(Endpoint.GeoLevel, null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MisEntityTypeModel>> GetEntityTypesAsync(CancellationToken cancellationToken = default)
    {
        return GetListAsync<MisEntityTypeModel>(Endpoint.EntityType, null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MisEntityModel>> GetEntitiesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<MisEntityModel>($"{Endpoint.Entity}?divId={divisionId}", null, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MisEntityModel>> GetEntityChildrenAsync(
        IReadOnlyList<int> entityIds, int childGeoLevelId, IReadOnlyList<int> childTypeIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentNullException.ThrowIfNull(childTypeIds);

        string childFilter = $"&childGeoLevelId={childGeoLevelId}" + string.Concat(childTypeIds.Select(id => $"&childTypeId={id}"));
        List<MisEntityModel> children = [];
        foreach (int[] parents in entityIds.Chunk(ParentsPerRequest))
        {
            string query = string.Join('&', parents.Select(id => $"entityId={id}"));
            try
            {
                children.AddRange(await GetListAsync<MisEntityModel>(
                    $"{Endpoint.EntityChildren}?{query}{childFilter}", null, cancellationToken).ConfigureAwait(false));
            }
            catch (ExternalServiceException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                // MIS answers 404 when the entities have no such children.
            }
        }

        return [.. children.DistinctBy(child => child.EntityId)];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MisOwnerPositionModel>> GetOwnerPositionsAsync(
        IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(roleIds);

        List<MisOwnerPositionModel> positions = [];
        foreach (int[] roles in roleIds.Chunk(RolesPerRequest))
        {
            string query = string.Join('&', roles.Select(id => $"roleId={id}"));
            try
            {
                positions.AddRange(await GetListAsync<MisOwnerPositionModel>(
                    $"{Endpoint.Position}?{query}", null, cancellationToken).ConfigureAwait(false));
            }
            catch (ExternalServiceException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                // MIS answers 404 when the roles have no positions.
            }
        }

        return positions;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<DepartmentModel>> GetDepartmentsAsync(CancellationToken cancellationToken = default)
    {
        return GetListAsync<DepartmentModel>(Endpoint.Department, null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<RoleTypeModel>> GetAllRoleTypesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<RoleTypeModel>($"{Endpoint.RoleType}?divId={divisionId}", null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<RoleModel>> GetAllRolesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<RoleModel>($"{Endpoint.Role}?divId={divisionId}", null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<RoleModel?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        return GetSingleOrNullAsync<RoleModel>($"{Endpoint.Role}?roleId={roleId}", r => r.Id == roleId, null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<RoleModel>> GetRolesByDepartmentIdAsync(int departmentId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<RoleModel>($"{Endpoint.Role}?deptId={departmentId}", null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PositionModel>> GetPositionsByRoleIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<PositionModel>($"{Endpoint.Position}?roleId={roleId}", null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PersonPositionModel>> GetPersonPositionsAsync(string personId, CancellationToken cancellationToken = default)
    {
        return GetListAsync<PersonPositionModel>($"{Endpoint.PersonPosition}?personId={Uri.EscapeDataString(personId)}", null, cancellationToken);
    }
}
