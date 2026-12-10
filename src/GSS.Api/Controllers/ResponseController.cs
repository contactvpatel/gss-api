using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages responses. A response belongs to a department: callers see and change only the responses of the
/// departments of their selected position and the departments ASM shares with it (x-app-department-id header plus department access). Another department's response is answered like a missing one
/// (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/responses")]
[Produces("application/json")]
public class ResponseController(IResponseService responseService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Response";

    /// <summary>
    /// Lists the responses of the caller's own and granted departments.
    /// </summary>
    /// <returns>Responses ordered by ID; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Responses, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<ResponseDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<ResponseDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<ResponseDto>>();
        }

        var responses = await responseService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(responses, "Responses retrieved successfully");
    }

    /// <summary>
    /// Gets a response by ID.
    /// </summary>
    /// <param name="id">Response ID.</param>
    /// <returns>The response, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Responses, AccessType.View)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<ResponseDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<ResponseDto>();
        }

        if (!await responseService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<ResponseDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, responseService.GetByIdAsync, EntityName, "Response retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a response. While any do, its text and department can't be changed.
    /// </summary>
    /// <param name="id">Response ID.</param>
    /// <returns>The surveys, or 404 if the response does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Responses, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<UsingSurveysDto>();
        }

        if (!await responseService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await responseService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Response surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a response.
    /// </summary>
    /// <param name="createDto">Response data.</param>
    /// <returns>201 with the created response, 400, 404 if the department is not one of the caller's, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Responses, AccessType.Create)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<ResponseDto>>> Create([FromBody] CreateResponseDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<ResponseDto>();
        }

        if (!scope.ManageableDepartmentIds.Contains(createDto.DepartmentId))
        {
            return HandleNotFound<ResponseDto>("Department", "ID", createDto.DepartmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => responseService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.ResponseId },
            "Response created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a response; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Response ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the response or the new department is not in the caller's departments, or 409 for a duplicate name or a new name or department for a response that surveys use.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Responses, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<ResponseDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateResponseDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<ResponseDto>();
        }

        if (!await responseService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<ResponseDto>(EntityName, "ID", id);
        }

        if (updateDto.DepartmentId is { } departmentId && !scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<ResponseDto>("Department", "ID", departmentId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => responseService.UpdateAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a response.
    /// </summary>
    /// <param name="id">Response ID.</param>
    /// <returns>204, 404 if it does not exist, is already deleted or is not in the caller's departments, or 409 if an active question or a survey uses the response.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Responses, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await responseService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, responseService.DeleteAsync, EntityName, cancellationToken);
    }

    /// <summary>The caller's own and ASM-granted departments (the caller is validated, and the scope cached for the request); null if not allowed.</summary>
    private Task<DepartmentAccessScope?> GetScopeAsync(CancellationToken cancellationToken)
    {
        return scopeProvider.GetScopeAsync(HttpContext, cancellationToken);
    }

    /// <summary>403 with generic text only: the reason is logged by the authorization handler, never returned.</summary>
    private ObjectResult AccessDenied<T>()
    {
        return ForbiddenResponse<T>("Access denied");
    }
}
