using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Regular expression operations. Regular expressions are shared by all departments.
/// </summary>
public interface IRegularExpressionService : IEntityService<RegularExpressionDto, CreateRegularExpressionDto, UpdateRegularExpressionDto>
{
    /// <summary>The surveys that use it: those of the departments by name, the rest only counted.</summary>
    Task<UsingSurveysDto> GetSurveysAsync(int regularExpressionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
