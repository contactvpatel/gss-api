using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Response operations. A response is owned by one department.
/// </summary>
public interface IResponseService : IEntityService<ResponseDto, CreateResponseDto, UpdateResponseDto>
{
    /// <summary>Gets the responses owned by the departments, by ID.</summary>
    Task<IReadOnlyList<ResponseDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The surveys that use the response: those of the departments by name, the rest only counted.
    /// </summary>
    Task<UsingSurveysDto> GetSurveysAsync(int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active response is owned by one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
