using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey as it is drawn for the people answering it, in one response, for the Preview page and embedded surveys. A
/// survey of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/render")]
[Produces("application/json")]
public class SurveyRenderController(
    ISurveyService surveyService,
    ISurveyRenderService renderService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets the survey's name, questions and layout, section names, active field rules and their codes, and its design
    /// and thank-you page.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The survey to draw, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyRenderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyRenderDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyRenderDto>>> GetRender(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyRenderDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, renderService.GetAsync, SurveyEntityName, "Survey render retrieved successfully", cancellationToken);
    }
}
