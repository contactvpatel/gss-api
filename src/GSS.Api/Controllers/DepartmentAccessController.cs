using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// The departments the caller may work in: those of the selected position plus the ones ASM shares with it.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/department-access")]
[Produces("application/json")]
public class DepartmentAccessController(IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    /// <summary>
    /// Lists the departments the caller may manage.
    /// </summary>
    /// <returns>Own departments first, then granted ones; each says whether it is granted. What the caller may do in them is set by the module permissions.</returns>
    [HttpGet("manageable-departments")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Application, AccessType.AllowAny)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<ManageableDepartmentDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<ManageableDepartmentDto>>>> GetManageableDepartments(CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<IReadOnlyList<ManageableDepartmentDto>>("Access denied");
        }

        IReadOnlyList<ManageableDepartmentDto> departments =
        [
            .. scope.OwnDepartmentIds.Select(id => new ManageableDepartmentDto { DepartmentId = id, IsGranted = false }),
            .. scope.GrantedDepartmentIds.Select(id => new ManageableDepartmentDto { DepartmentId = id, IsGranted = true })
        ];
        return OkResponse(departments, "Manageable departments retrieved successfully");
    }
}
