using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Survey type operations. A survey type is owned by one department.
/// </summary>
public interface ISurveyTypeService : IEntityService<SurveyTypeDto, CreateSurveyTypeDto, UpdateSurveyTypeDto>
{
    /// <summary>Gets the survey types owned by the departments, by ID.</summary>
    Task<IReadOnlyList<SurveyTypeDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active survey type is owned by one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The surveys that use it: those of the departments by name, the rest only counted.</summary>
    Task<UsingSurveysDto> GetSurveysAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
