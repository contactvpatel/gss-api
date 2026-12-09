using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages survey types. A survey type belongs to a department: callers see and change only the survey types of the
/// departments of their selected position and the departments ASM shares with it (x-app-department-id header plus department access). Another department's survey type is answered like a missing one
/// (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/survey-types")]
[Produces("application/json")]
public class SurveyTypeController(ISurveyTypeService surveyTypeService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Survey type";

    /// <summary>
    /// Lists the survey types of the caller's own and granted departments.
    /// </summary>
    /// <returns>Survey types ordered by ID; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyTypeDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyTypeDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<SurveyTypeDto>>();
        }

        var surveyTypes = await surveyTypeService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveyTypes, "Survey Types retrieved successfully");
    }

    /// <summary>
    /// Gets a survey type by ID.
    /// </summary>
    /// <param name="id">Survey type ID.</param>
    /// <returns>The survey type, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyTypeDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyTypeDto>();
        }

        if (!await surveyTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyTypeDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, surveyTypeService.GetByIdAsync, EntityName, "Survey type retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a survey type.
    /// </summary>
    /// <param name="id">Survey type ID.</param>
    /// <returns>The surveys, or 404 if the survey type does not exist or is not in the caller's departments. Surveys of departments the caller cannot manage are only counted.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<UsingSurveysDto>("Access denied");
        }

        if (!await surveyTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await surveyTypeService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Survey type surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a survey type.
    /// </summary>
    /// <param name="createDto">Survey type data.</param>
    /// <returns>201 with the created survey type, 400, 404 if the department is not one of the caller's, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.Create)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyTypeDto>>> Create([FromBody] CreateSurveyTypeDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyTypeDto>();
        }

        if (!scope.ManageableDepartmentIds.Contains(createDto.DepartmentId))
        {
            return HandleNotFound<SurveyTypeDto>("Department", "ID", createDto.DepartmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => surveyTypeService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.SurveyTypeId },
            "Survey type created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a survey type; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Survey type ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the survey type or the new department is not in the caller's departments, or 409 for a duplicate name.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyTypeDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateSurveyTypeDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyTypeDto>();
        }

        if (!await surveyTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyTypeDto>(EntityName, "ID", id);
        }

        if (updateDto.DepartmentId is { } departmentId && !scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<SurveyTypeDto>("Department", "ID", departmentId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => surveyTypeService.UpdateAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a survey type.
    /// </summary>
    /// <param name="id">Survey type ID.</param>
    /// <returns>204, 404 if it does not exist, is already deleted or is not in the caller's departments, or 409 if the survey type has active sub-types.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveyTypes, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await surveyTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, surveyTypeService.DeleteAsync, EntityName, cancellationToken);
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
