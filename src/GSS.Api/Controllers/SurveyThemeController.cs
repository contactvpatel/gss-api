using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// The themes a survey can be designed from: the GSS themes and those of the caller's own and granted departments. A
/// department's themes can be added, changed and deleted; GSS themes can't. A theme of a department the caller can't
/// manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/survey-themes")]
[Produces("application/json")]
public class SurveyThemeController(ISurveyThemeService surveyThemeService, IDepartmentAccessScopeProvider scopeProvider)
    : ApiControllerBase
{
    private const string EntityName = "Survey theme";

    /// <summary>
    /// Lists the GSS default theme, the other GSS themes, then the themes of the caller's departments.
    /// </summary>
    /// <returns>The themes, each with every design setting.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyThemeDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyThemeDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<IReadOnlyList<SurveyThemeDto>>();
        }

        var themes = await surveyThemeService.GetAvailableAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(themes, "Survey themes retrieved successfully");
    }

    /// <summary>
    /// Gets a GSS theme or one of the caller's departments' themes.
    /// </summary>
    /// <param name="id">Theme ID.</param>
    /// <returns>The theme, or 404.</returns>
    [HttpGet("{id:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyThemeDto>>> GetById([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyThemeDto>();
        }

        return await GetByIdOrNotFoundAsync(
            id,
            (themeId, ct) => surveyThemeService.GetAsync(themeId, scope.ManageableDepartmentIds, ct),
            EntityName,
            "Survey theme retrieved successfully",
            cancellationToken);
    }

    /// <summary>
    /// Adds a theme to one of the caller's departments. Settings left out take the GSS default's values.
    /// </summary>
    /// <param name="saveDto">The theme.</param>
    /// <returns>201 with the theme, 400, 404 if the department is not one of the caller's, or 409 for a duplicate name.</returns>
    [HttpPost]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Create)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyThemeDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyThemeDto>>> Create(
        [FromBody] SaveSurveyThemeDto saveDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<SurveyThemeDto>();
        }

        if (saveDto.DepartmentId is not { } departmentId)
        {
            return BadRequestResponse<SurveyThemeDto>("Validation failed", "Department is required.");
        }

        if (!scope.ManageableDepartmentIds.Contains(departmentId))
        {
            return HandleNotFound<SurveyThemeDto>("Department", "ID", departmentId);
        }

        return await CreateResourceOrErrorAsync(
            ct => surveyThemeService.CreateAsync(saveDto, ct),
            nameof(GetById),
            t => new { id = t.SurveyThemeId },
            "Survey theme created successfully",
            cancellationToken);
    }

    /// <summary>
    /// Replaces one of the caller's departments' themes. Surveys using it change at once; their own settings are kept.
    /// </summary>
    /// <param name="id">Theme ID.</param>
    /// <param name="saveDto">The whole theme.</param>
    /// <returns>204, 400, 404, or 409 for a duplicate name or a GSS theme.</returns>
    [HttpPut("{id:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        [FromRoute] int id, [FromBody] SaveSurveyThemeDto saveDto, CancellationToken cancellationToken)
    {
        if (await GetScopeAsync(cancellationToken) is not { } scope)
        {
            return AccessDenied<object>();
        }

        return await UpdateOrNotFoundAsync(
            id,
            (themeId, ct) => surveyThemeService.UpdateAsync(themeId, saveDto, scope.ManageableDepartmentIds, ct),
            EntityName,
            cancellationToken);
    }

    /// <summary>
    /// Deletes one of the caller's departments' themes, once no survey uses it.
    /// </summary>
    /// <param name="id">Theme ID.</param>
    /// <returns>204, 404, or 409 while surveys use the theme or for a GSS theme.</returns>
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

        return await DeleteOrNotFoundAsync(
            id,
            (themeId, ct) => surveyThemeService.DeleteAsync(themeId, scope.ManageableDepartmentIds, ct),
            EntityName,
            cancellationToken);
    }

    private Task<DepartmentAccessScope?> GetScopeAsync(CancellationToken cancellationToken)
    {
        return scopeProvider.GetScopeAsync(HttpContext, cancellationToken);
    }

    private ObjectResult AccessDenied<T>()
    {
        return ForbiddenResponse<T>("Access denied");
    }
}
