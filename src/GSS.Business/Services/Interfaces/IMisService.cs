using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// MIS organization data: departments, roles, positions.
/// </summary>
public interface IMisService
{
    /// <summary>
    /// Gets departments for a division.
    /// </summary>
    Task<IReadOnlyList<DepartmentDto>> GetAllDepartmentsAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a department by ID.
    /// </summary>
    Task<DepartmentDto?> GetDepartmentByIdAsync(int departmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the geo levels of a division, by ID.
    /// </summary>
    Task<IReadOnlyList<MisGeoLevelDto>> GetGeoLevelsAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the entity types of a division, by name.
    /// </summary>
    Task<IReadOnlyList<MisEntityTypeDto>> GetEntityTypesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the entities of a division, by name.
    /// </summary>
    Task<IReadOnlyList<MisEntityDto>> GetEntitiesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the positions of the roles with their holders and assigned entities; not cached.
    /// </summary>
    Task<IReadOnlyList<MisOwnerPositionDto>> GetOwnerPositionsAsync(
        IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a division's entities of one geo level below the given entities, by name, limited to the given types when
    /// any are given.
    /// </summary>
    Task<IReadOnlyList<MisEntityDto>> GetEntityChildrenAsync(
        int divisionId,
        IReadOnlyList<int> entityIds,
        int childGeoLevelId,
        IReadOnlyList<int> childTypeIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets role types for a division.
    /// </summary>
    Task<IReadOnlyList<RoleTypeDto>> GetAllRoleTypesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets roles for a division.
    /// </summary>
    Task<IReadOnlyList<RoleDto>> GetAllRolesAsync(int divisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a role by ID.
    /// </summary>
    Task<RoleDto?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets roles for a department.
    /// </summary>
    Task<IReadOnlyList<RoleDto>> GetRolesByDepartmentIdAsync(int departmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets positions for a role.
    /// </summary>
    Task<IReadOnlyList<PositionDto>> GetPositionsByRoleIdAsync(int roleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a person's positions, cached until <paramref name="tokenExpiresAtUtc"/>.
    /// </summary>
    Task<IReadOnlyList<PersonPositionDto>> GetPersonPositionsAsync(string personId, DateTimeOffset? tokenExpiresAtUtc, CancellationToken cancellationToken = default);
}
