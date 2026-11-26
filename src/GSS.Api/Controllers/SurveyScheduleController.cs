using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A Karyakar Report survey's schedule: its geo level, dates and frequency. A survey of a department the caller can't
/// manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/schedule")]
[Produces("application/json")]
public class SurveyScheduleController(
    ISurveyService surveyService,
    ISurveyScheduleService surveyScheduleService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets the survey's schedule and the geo levels it can use.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The schedule (null when there is none) and geo levels, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyScheduleStepDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyScheduleStepDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyScheduleStepDto>>> GetSchedule(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyScheduleStepDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyScheduleService.GetAsync, SurveyEntityName, "Survey schedule retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Creates or replaces the survey's schedule. The geo level can't change while the survey has coverage.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="saveDto">The whole schedule.</param>
    /// <returns>204, 400, 404, or 409.</returns>
    [HttpPut]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SaveSchedule(
        [FromRoute] int id, [FromBody] SaveSurveyScheduleDto saveDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            id,
            (surveyId, ct) => surveyScheduleService.SaveAsync(surveyId, saveDto, ct),
            SurveyEntityName,
            cancellationToken);
    }
}
