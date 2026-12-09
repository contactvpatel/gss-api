using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Manages sections. A section belongs to a department: callers see and change only the sections of the
/// departments of their selected position and the departments ASM shares with it (x-app-department-id header plus department access). Another department's section is answered like a missing one
/// (404), so IDs cannot be probed.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/sections")]
[Produces("application/json")]
public class SectionController(ISectionService sectionService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase
{
    private const string EntityName = "Section";

    /// <summary>
    /// Lists the sections of the caller's own and granted departments.
    /// </summary>
    /// <returns>Sections ordered by ID; an empty list when there are none.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Sections, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SectionDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SectionDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<SectionDto>>();
        }

        var sections = await sectionService.GetByDepartmentsAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(sections, "Sections retrieved successfully");
    }

    /// <summary>
    /// Gets a section by ID.
    /// </summary>
    /// <param name="id">Section ID.</param>
    /// <returns>The section, or 404 if it does not exist or is not in the caller's departments.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Sections, AccessType.View)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SectionDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SectionDto>();
        }

        if (!await sectionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SectionDto>(EntityName, "ID", id);
        }

        return await GetByIdOrNotFoundAsync(id, sectionService.GetByIdAsync, EntityName, "Section retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Lists the surveys that use a section.
    /// </summary>
    /// <param name="id">Section ID.</param>
    /// <returns>The surveys, or 404 if the section does not exist or is not in the caller's departments. Surveys of departments the caller cannot manage are only counted.</returns>
    [HttpGet("{id:int:min(1)}/surveys")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Sections, AccessType.View)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<UsingSurveysDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<UsingSurveysDto>>> GetSurveys([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<UsingSurveysDto>("Access denied");
        }

        if (!await sectionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<UsingSurveysDto>(EntityName, "ID", id);
        }

        var surveys = await sectionService.GetSurveysAsync(id, scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(surveys, "Section surveys retrieved successfully");
    }

    /// <summary>
    /// Creates a section.
    /// </summary>
    /// <param name="createDto">Section data.</param>
    /// <returns>201 with the created section, 400, 404 if the department is not one of the caller's, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Sections, AccessType.Create)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SectionDto>>> Create([FromBody] CreateSectionDto createDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SectionDto>();
        }

        if (!scope.ManageableDepartmentIds.Contains(createDto.DepartmentId))
        {
            return HandleNotFound<SectionDto>("Department", "ID", createDto.DepartmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => sectionService.CreateAsync(createDto, ct),
            nameof(GetById),
            r => new { id = r.SectionId },
            "Section created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Updates a section; omitted or null fields stay unchanged.
    /// </summary>
    /// <param name="id">Section ID.</param>
    /// <param name="updateDto">Update data.</param>
    /// <returns>204, 400, 404 if the section or the new department is not in the caller's departments, or 409 for a duplicate name.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Sections, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SectionDto>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateSectionDto updateDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SectionDto>();
        }

        if (!await sectionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<SectionDto>(EntityName, "ID", id);
        }

        if (updateDto.DepartmentId is { } departmentId && !scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<SectionDto>("Department", "ID", departmentId);
        }

        return await UpdateOrNotFoundAsync(
            id,
            (identifier, ct) => sectionService.UpdateAsync(identifier, updateDto, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Soft-deletes a section.
    /// </summary>
    /// <param name="id">Section ID.</param>
    /// <returns>204, 404 if it does not exist, is already deleted or is not in the caller's departments, or 409 if the section has active survey templates.</returns>
    [HttpDelete("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Sections, AccessType.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        if (!await sectionService.IsInDepartmentsAsync(id, scope.ManageableDepartmentIds, cancellationToken))
        {
            return HandleNotFound<object>(EntityName, "ID", id);
        }

        return await DeleteOrNotFoundAsync(id, sectionService.DeleteAsync, EntityName, cancellationToken);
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
