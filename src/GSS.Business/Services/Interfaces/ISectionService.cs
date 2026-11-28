using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Section operations. A section is owned by one department.
/// </summary>
public interface ISectionService : IEntityService<SectionDto, CreateSectionDto, UpdateSectionDto>
{
    /// <summary>Gets the sections owned by the departments, by ID.</summary>
    Task<IReadOnlyList<SectionDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active section is owned by one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The surveys that use it: those of the departments by name, the rest only counted.</summary>
    Task<UsingSurveysDto> GetSurveysAsync(int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
