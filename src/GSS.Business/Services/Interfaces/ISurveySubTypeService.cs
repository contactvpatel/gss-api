using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Survey sub-type operations. Department ownership is the owning survey type's department.
/// </summary>
public interface ISurveySubTypeService : IEntityService<SurveySubTypeDto, CreateSurveySubTypeDto, UpdateSurveySubTypeDto>
{
    /// <summary>Gets the sub-types of survey types owned by the departments (optionally one survey type), by ID.</summary>
    Task<IReadOnlyList<SurveySubTypeDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, int? surveyTypeId = null, CancellationToken cancellationToken = default);

    /// <summary>True if the survey type is active and owned by one of the departments.</summary>
    Task<bool> IsSurveyTypeInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the sub-type (even a deleted one) belongs to a survey type owned by one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveySubTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The surveys that use it: those of the departments by name, the rest only counted.</summary>
    Task<UsingSurveysDto> GetSurveysAsync(int surveySubTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
