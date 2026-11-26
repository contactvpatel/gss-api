using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A Karyakar Report survey's owners: the primary and secondary roles. A survey of a department the caller can't manage
/// is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/owners")]
[Produces("application/json")]
public class SurveyOwnerController(
    ISurveyService surveyService,
    ISurveyOwnerService surveyOwnerService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets the survey's owners.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The owners, 400, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyOwnersDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyOwnersDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyOwnersDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyOwnersDto>>> GetOwners(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyOwnersDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyOwnerService.GetAsync, SurveyEntityName, "Survey owners retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Replaces the survey's owners. A role not already an owner must belong to the survey's department.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="saveDto">All owners.</param>
    /// <returns>204, 400, 404, or 409.</returns>
    [HttpPut]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SaveOwners(
        [FromRoute] int id, [FromBody] SaveSurveyOwnersDto saveDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            id,
            (surveyId, ct) => surveyOwnerService.SaveAsync(surveyId, saveDto, ct),
            SurveyEntityName,
            cancellationToken);
    }
}
