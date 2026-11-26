using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's wizard progress, publishing and unpublishing. A survey of a department the caller can't manage is
/// answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}")]
[Produces("application/json")]
public class SurveyPublishController(
    ISurveyService surveyService,
    ISurveyProgressService surveyProgressService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets each wizard step's state and whether the survey can be published.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The progress, or 404.</returns>
    [HttpGet("progress")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyProgressDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyProgressDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyProgressDto>>> GetProgress(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyProgressDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyProgressService.GetAsync, SurveyEntityName, "Survey progress retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Publishes the survey, making it active.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>204 (also when already published), 404, or 409 naming what prevents publishing.</returns>
    [HttpPost("publish")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(id, surveyProgressService.PublishAsync, SurveyEntityName, cancellationToken);
    }

    /// <summary>
    /// Unpublishes the survey, making it inactive.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>204 (also when not published) or 404.</returns>
    [HttpPost("unpublish")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unpublish([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(id, surveyProgressService.UnpublishAsync, SurveyEntityName, cancellationToken);
    }
}
