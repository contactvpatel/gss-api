using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;

namespace GSS.Business.Helpers;

/// <summary>
/// The MIS division of a survey's department, which decides the geo levels and entities its steps can use. Call these
/// before a transaction: they may call MIS.
/// </summary>
internal static class SurveyDivision
{
    public const string UnknownDepartment = "The survey's department is not known to MIS.";

    /// <summary>The department's division, or null when MIS does not know the department.</summary>
    public static async Task<int?> FindDivisionAsync(
        this IMisService mis, int departmentId, CancellationToken cancellationToken)
    {
        var department = await mis.GetDepartmentByIdAsync(departmentId, cancellationToken).ConfigureAwait(false);
        return department is { DivisionId: > 0 } ? department.DivisionId : null;
    }

    /// <summary>The geo levels of the department's division, or null when MIS does not know the department.</summary>
    public static async Task<IReadOnlyList<MisGeoLevelDto>?> GetDivisionGeoLevelsAsync(
        this IMisService mis, int departmentId, CancellationToken cancellationToken)
    {
        return await mis.FindDivisionAsync(departmentId, cancellationToken).ConfigureAwait(false) is { } divisionId
            ? await mis.GetGeoLevelsAsync(divisionId, cancellationToken).ConfigureAwait(false)
            : null;
    }
}
