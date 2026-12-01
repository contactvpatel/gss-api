using GSS.Core.Models;

namespace GSS.Core.Interfaces.Services;

/// <summary>
/// MIS HTTP client (departments, roles, positions). Business wraps it with caching.
/// </summary>
public interface IMisService
{
    /// <summary>Gets every MIS department (all divisions).</summary>
    Task<IReadOnlyList<DepartmentModel>> GetDepartmentsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets every MIS geo level (all divisions).</summary>
    Task<IReadOnlyList<MisGeoLevelModel>> GetGeoLevelsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets every MIS entity type (all divisions).</summary>
    Task<IReadOnlyList<MisEntityTypeModel>> GetEntityTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the positions of the roles with their holders and assigned entities. No role IDs, or no positions, is an
    /// empty list.
    /// </summary>
    Task<IReadOnlyList<MisOwnerPositionModel>> GetOwnerPositionsAsync(
        IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default);

    /// <summary>Gets the entities of a division.</summary>
    Task<IReadOnlyList<MisEntityModel>> GetEntitiesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the entities of one geo level below the given entities, limited to the given types when any are given. No
    /// entity IDs, or no children, is an empty list.
    /// </summary>
    Task<IReadOnlyList<MisEntityModel>> GetEntityChildrenAsync(
        IReadOnlyList<int> entityIds, int childGeoLevelId, IReadOnlyList<int> childTypeIds, CancellationToken cancellationToken = default);

    /// <summary>Gets role types for a division.</summary>
    Task<IReadOnlyList<RoleTypeModel>> GetAllRoleTypesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>Gets roles for a division.</summary>
    Task<IReadOnlyList<RoleModel>> GetAllRolesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>Gets a role, or null.</summary>
    Task<RoleModel?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default);

    /// <summary>Gets roles for a department.</summary>
    Task<IReadOnlyList<RoleModel>> GetRolesByDepartmentIdAsync(int departmentId, CancellationToken cancellationToken = default);

    /// <summary>Gets positions for a role.</summary>
    Task<IReadOnlyList<PositionModel>> GetPositionsByRoleIdAsync(int roleId, CancellationToken cancellationToken = default);

    /// <summary>Gets a person's positions.</summary>
    Task<IReadOnlyList<PersonPositionModel>> GetPersonPositionsAsync(string personId, CancellationToken cancellationToken = default);

    /// <summary>Gets a position with its holder, departments and assigned entities, or null.</summary>
    Task<MisPositionDetailModel?> GetPositionDetailAsync(int positionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the positions of a role in the departments and entities, with their holders. No department or entity IDs,
    /// or no positions, is an empty list.
    /// </summary>
    Task<IReadOnlyList<MisPositionDetailModel>> GetRolePositionsAsync(
        IReadOnlyList<int> departmentIds, IReadOnlyList<int> entityIds, int roleId, CancellationToken cancellationToken = default);

    /// <summary>Gets the person IDs of a MIS person list; empty when it has none.</summary>
    Task<IReadOnlyList<int>> GetPersonListIdsAsync(string listCode, int categoryId, CancellationToken cancellationToken = default);

    /// <summary>Gets the names of the persons. No person IDs is an empty list.</summary>
    Task<IReadOnlyList<MisPersonModel>> GetPersonProfilesAsync(IReadOnlyList<int> personIds, CancellationToken cancellationToken = default);
}
