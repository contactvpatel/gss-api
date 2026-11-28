using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages surveys and their basic information. A survey belongs to a department: callers see and change only the
/// surveys of the departments of their selected position and the departments ASM shares with it (x-app-department-id
/// header plus department access). Another department's survey is answered like a missing one (404), so IDs cannot be
/// probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys")]
[Produces("application/json")]
public class SurveyController(
    ISurveyService surveyService,
    ISurveyCloneService surveyCloneService,
    IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Survey";

    /// <summary>
    /// Lists the surveys of the caller's own and granted departments.
    /// </summary>
    /// <returns>Surveys ordered by name; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<SurveyDto>>();
        }

        var surveys = await surveyService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Surveys retrieved successfully");
    }

    /// <summary>
    /// Lists the values of the survey pickers.
    /// </summary>
    /// <returns>Each picker's values in display order.</returns>
    [HttpGet("lookups")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyLookupsDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<SurveyLookupsDto>>> GetLookups(CancellationToken cancellationToken)
    {
        var lookups = await surveyService.GetLookupsAsync(cancellationToken);
        return OkResponse(lookups, "Survey lookups retrieved successfully");
    }

    /// <summary>
    /// Gets a survey by ID.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The survey, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyDto>();
        }

        if (!await surveyService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, surveyService.GetDetailAsync, EntityName, "Survey retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Gets whether a survey is assigned and has collected answers, which limits how it can still change.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The survey's activity, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}/activity")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyActivityDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyActivityDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyActivityDto>>> GetActivity([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyActivityDto>();
        }

        if (!await surveyService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyActivityDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyService.GetActivityAsync, EntityName, "Survey activity retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Creates an inactive survey.
    /// </summary>
    /// <param name="createDto">Basic information.</param>
    /// <returns>201 with the created survey, 400 (unknown sub-type or code), or 404 if the department is not one of the caller's.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Create)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyDto>>> Create([FromBody] CreateSurveyDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyDto>();
        }

        if (!scope.ManageableDepartmentIds.Contains(createDto.DepartmentId))
        {
            return HandleNotFound<SurveyDto>("Department", "ID", createDto.DepartmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => surveyService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.SurveyId },
            "Survey created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Copies a survey with its questions, rules, schedule, owners and coverage into a new inactive survey.
    /// Assignments and responses are not copied.
    /// </summary>
    /// <param name="id">Survey ID to copy.</param>
    /// <param name="cloneDto">Name of the new survey.</param>
    /// <returns>201 with the new survey, 400, or 404 if the survey does not exist or is not in the caller's departments.</returns>
    [HttpPost("{id:int:min(1)}/clone")]
    [Idempotent]
    [AsmAuthorize(ModuleCode.CloneSurvey, AccessType.Access)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyDto>>> Clone(
        [FromRoute] int id, [FromBody] CloneSurveyDto cloneDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyDto>();
        }

        if (!await surveyService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyDto>(EntityName, "ID", id);
        }

        return await CreateResourceOrErrorAsync(
            ct => surveyCloneService.CloneAsync(id, cloneDto, ct),
            nameof(GetById),
            r => new { id = r.SurveyId },
            "Survey cloned successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a survey's basic information; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the survey or the new department is not one of the caller's, or 409 when a survey with questions or coverage would change department, an assigned or answered one its assignment type, or an answered one its anonymity.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateSurveyDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyDto>();
        }

        if (!await surveyService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SurveyDto>(EntityName, "ID", id);
        }

        if (updateDto.DepartmentId is { } departmentId && !scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<SurveyDto>("Department", "ID", departmentId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => surveyService.UpdateBasicInfoAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a survey.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>204 (also when already deleted), 404, or 409 for a survey that is published, assigned or has collected answers.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await surveyService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, surveyService.DeleteUnderLockAsync, EntityName, cancellationToken);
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
