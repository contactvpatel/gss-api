using GSS.Core.Interfaces.Services;
using GSS.Core.Models;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// The MIS organization data the survey tests need: <see cref="SurveyApi.Department"/> in division 5, with one region,
/// two centers of different types and two roles. Calls the survey features do not make throw.
/// </summary>
public sealed class FakeMisService : IMisService
{
    public const int Division = 5;
    public const int RegionLevel = 2;
    public const int CenterLevel = 3;
    public const int Region = 20;
    public const int Center = 30;
    public const int CenterType = 40;
    public const int OtherCenter = 31;
    public const int Primary = 500;
    public const int Secondary = 501;

    private static readonly MisEntityModel[] Centers =
    [
        new() { DivisionId = Division, EntityId = Center, GeoLevelId = CenterLevel, EntityTypeId = CenterType, Name = "North Center" },
        new() { DivisionId = Division, EntityId = OtherCenter, GeoLevelId = CenterLevel, EntityTypeId = 41, Name = "South Center" }
    ];

    public Task<IReadOnlyList<DepartmentModel>> GetDepartmentsAsync(CancellationToken cancellationToken = default)
    {
        return List(new DepartmentModel { DepartmentId = SurveyApi.Department, DivisionId = Division, DepartmentName = "Survey" });
    }

    public Task<IReadOnlyList<MisGeoLevelModel>> GetGeoLevelsAsync(CancellationToken cancellationToken = default)
    {
        return List(
            new MisGeoLevelModel { DivisionId = Division, GeoLevelId = RegionLevel, Name = "Region" },
            new MisGeoLevelModel { DivisionId = Division, GeoLevelId = CenterLevel, Name = "Center" });
    }

    public Task<IReadOnlyList<MisEntityTypeModel>> GetEntityTypesAsync(CancellationToken cancellationToken = default)
    {
        return List(
            new MisEntityTypeModel { DivisionId = Division, EntityTypeId = CenterType, GeoLevelId = CenterLevel, Name = "Yuvak" },
            new MisEntityTypeModel { DivisionId = Division, EntityTypeId = 41, GeoLevelId = CenterLevel, Name = "Bal" });
    }

    public Task<IReadOnlyList<MisEntityModel>> GetEntitiesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        return List([
            new MisEntityModel { DivisionId = Division, EntityId = Region, GeoLevelId = RegionLevel, Name = "North" }, .. Centers
        ]);
    }

    public Task<IReadOnlyList<MisEntityModel>> GetEntityChildrenAsync(
        IReadOnlyList<int> entityIds, int childGeoLevelId, IReadOnlyList<int> childTypeIds, CancellationToken cancellationToken = default)
    {
        return List([
            .. Centers.Where(c => entityIds.Contains(Region) && c.GeoLevelId == childGeoLevelId
                && (childTypeIds.Count == 0 || childTypeIds.Contains(c.EntityTypeId)))
        ]);
    }

    public Task<IReadOnlyList<RoleModel>> GetRolesByDepartmentIdAsync(int departmentId, CancellationToken cancellationToken = default)
    {
        return List(new RoleModel { Id = Primary, Name = "Lead" }, new RoleModel { Id = Secondary, Name = "Helper" });
    }

    /// <summary>One primary holder at <see cref="Center"/> (none at <see cref="OtherCenter"/>) and one helper above it.</summary>
    public Task<IReadOnlyList<MisOwnerPositionModel>> GetOwnerPositionsAsync(
        IReadOnlyList<int> roleIds, CancellationToken cancellationToken = default)
    {
        MisOwnerPositionModel[] positions =
        [
            new()
            {
                PositionId = 1,
                RoleId = Primary,
                EntityId = Center,
                PersonId = 900,
                AssignedEntities = [new() { HierarchyName = "/North/North Center" }]
            },
            new() { PositionId = 2, RoleId = Secondary, PersonId = 901, AssignedEntities = [new() { HierarchyName = "/North" }] }
        ];
        return List([.. positions.Where(p => roleIds.Contains(p.RoleId))]);
    }

    public Task<IReadOnlyList<RoleTypeModel>> GetAllRoleTypesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<RoleModel>> GetAllRolesAsync(int divisionId, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<RoleModel?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<PositionModel>> GetPositionsByRoleIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<IReadOnlyList<PersonPositionModel>> GetPersonPositionsAsync(string personId, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    /// <summary>A position (<see cref="Position"/>) held by <see cref="PositionHolder"/>, looking after the region.</summary>
    public const int Position = 900;
    public const int PositionHolder = 4242;
    public const int PositionRole = 77;

    public Task<MisPositionDetailModel?> GetPositionDetailAsync(int positionId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(positionId == Position
            ? new MisPositionDetailModel
            {
                PositionId = Position,
                RoleId = PositionRole,
                PersonId = PositionHolder,
                Departments = [new DepartmentModel { DepartmentId = SurveyApi.Department, DivisionId = Division, DepartmentName = "Survey" }],
                AssignedEntities = [new MisEntityModel { DivisionId = Division, EntityId = Region, GeoLevelId = RegionLevel, Name = "North" }]
            }
            : null);
    }

    public Task<IReadOnlyList<MisPositionDetailModel>> GetRolePositionsAsync(
        IReadOnlyList<int> departmentIds, IReadOnlyList<int> entityIds, int roleId, CancellationToken cancellationToken = default)
    {
        return List<MisPositionDetailModel>();
    }

    public Task<IReadOnlyList<int>> GetPersonListIdsAsync(string listCode, int categoryId, CancellationToken cancellationToken = default)
    {
        return List(7001, 7002);
    }

    public Task<IReadOnlyList<MisPersonModel>> GetPersonProfilesAsync(IReadOnlyList<int> personIds, CancellationToken cancellationToken = default)
    {
        return List(
            new MisPersonModel { PersonId = 7002, FirstName = "Bhakti", LastName = "Swami" },
            new MisPersonModel { PersonId = 7001, FirstName = "Atma", LastName = "Swami" });
    }

    private static Task<IReadOnlyList<T>> List<T>(params T[] items)
    {
        return Task.FromResult<IReadOnlyList<T>>(items);
    }
}
