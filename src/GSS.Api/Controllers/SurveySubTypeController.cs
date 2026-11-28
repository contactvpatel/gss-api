using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages survey sub-types. A sub-type belongs to a survey type, which belongs to a department: callers see and
/// change only the sub-types of the departments of their selected position and the departments ASM shares with it (x-app-department-id header plus department access). Another department's sub-type
/// or survey type is answered like a missing one (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/survey-sub-types")]
[Produces("application/json")]
public class SurveySubTypeController(ISurveySubTypeService surveySubTypeService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Survey sub-type";

    /// <summary>
    /// Lists the survey sub-types of the caller's own and granted departments.
    /// </summary>
    /// <param name="surveyTypeId">Only the sub-types of this survey type; omit for all.</param>
    /// <returns>Sub-types ordered by ID; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveySubTypeDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveySubTypeDto>>>> GetAll(
        [FromQuery] int? surveyTypeId,
        CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<SurveySubTypeDto>>();
        }

        var subTypes = await surveySubTypeService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, surveyTypeId, cancellationToken);
        return OkResponse(subTypes, "Survey Sub Types retrieved successfully");
    }

    /// <summary>
    /// Gets a survey sub-type by ID.
    /// </summary>
    /// <param name="id">Survey sub-type ID.</param>
    /// <returns>The sub-type, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveySubTypeDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveySubTypeDto>();
        }

        if (!await surveySubTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveySubTypeDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, surveySubTypeService.GetByIdAsync, EntityName, "Survey sub-type retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a survey sub-type.
    /// </summary>
    /// <param name="id">Survey sub-type ID.</param>
    /// <returns>The surveys, or 404 if the survey sub-type does not exist or is not in the caller's departments. Surveys of departments the caller cannot manage are only counted.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<UsingSurveysDto>("Access denied");
        }

        if (!await surveySubTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await surveySubTypeService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Survey sub-type surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a survey sub-type.
    /// </summary>
    /// <param name="createDto">Sub-type data.</param>
    /// <returns>201 with the created sub-type, 400, 404 if the survey type is not in the caller's departments, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.Create)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveySubTypeDto>>> Create([FromBody] CreateSurveySubTypeDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveySubTypeDto>();
        }

        if (!await surveySubTypeService.IsSurveyTypeInDepartmentsAsync(createDto.SurveyTypeId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveySubTypeDto>("Survey type", "ID", createDto.SurveyTypeId);
        }

        return await CreateResourceOrErrorAsync(
            ct => surveySubTypeService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.SurveySubTypeId },
            "Survey sub-type created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a survey sub-type; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Survey sub-type ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the sub-type or the new survey type is not in the caller's departments, or 409 for a duplicate name.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveySubTypeDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateSurveySubTypeDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveySubTypeDto>();
        }

        if (!await surveySubTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveySubTypeDto>(EntityName, "ID", id);
        }

        if (updateDto.SurveyTypeId is { } surveyTypeId
            && !await surveySubTypeService.IsSurveyTypeInDepartmentsAsync(surveyTypeId, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveySubTypeDto>("Survey type", "ID", surveyTypeId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => surveySubTypeService.UpdateAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a survey sub-type.
    /// </summary>
    /// <param name="id">Survey sub-type ID.</param>
    /// <returns>204 (also when already deleted), 404, or 409 if an active survey uses the sub-type.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.SurveySubTypes, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await surveySubTypeService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, surveySubTypeService.DeleteAsync, EntityName, cancellationToken);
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
