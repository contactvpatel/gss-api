using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Regular expression operations. Regular expressions are shared by all departments.
/// </summary>
public interface IRegularExpressionService : IEntityService<RegularExpressionDto, CreateRegularExpressionDto, UpdateRegularExpressionDto>;
