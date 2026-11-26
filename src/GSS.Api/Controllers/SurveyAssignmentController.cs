using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Assigns a published Karyakar Report survey to the people holding its owner roles in the entities it covers. Another
/// department's survey is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/assignment")]
[Produces("application/json")]
public class SurveyAssignmentController(
    ISurveyService surveyService,
    ISurveyAssignmentService surveyAssignmentService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Lists the months the survey can be assigned for.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The months with their report dates, 400, 404, or 409 when the survey cannot be assigned yet.</returns>
    [HttpGet("periods")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.SurveyAssignment, AccessType.Access)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyAssignmentPeriodDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyAssignmentPeriodDto>>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyAssignmentPeriodDto>>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyAssignmentPeriodDto>>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyAssignmentPeriodDto>>>> GetPeriods(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyAssignmentPeriodDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyAssignmentService.GetPeriodsAsync, SurveyEntityName, "Survey periods retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Shows what assigning the months would add, without saving anything.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="request">The months.</param>
    /// <returns>Counts in total and per entity, 400, 404, or 409 when the survey cannot be assigned.</returns>
    // Not [Idempotent]: the answer is built from MIS data, and nothing is written.
    [HttpPost("preview")]
    [AsmAuthorize(ModuleCode.SurveyAssignment, AccessType.Access)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyAssignmentSummaryDto>>> Preview(
        [FromRoute] int id, [FromBody] SurveyAssignmentRequestDto request, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyAssignmentSummaryDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => surveyAssignmentService.PreviewAsync(id, request, ct),
            SurveyEntityName,
            "ID",
            id,
            "Assignment preview retrieved successfully",
            cancellationToken);
    }

    /// <summary>
    /// Assigns the survey for the months, adding only what is missing.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="request">The months.</param>
    /// <returns>What was added, 400, 404, or 409 when the survey cannot be assigned or nobody can be.</returns>
    // Not [Idempotent]: the rows are built from MIS data, and adding only missing rows already makes a retry harmless.
    [HttpPost]
    [AsmAuthorize(ModuleCode.SurveyAssignment, AccessType.Access)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyAssignmentSummaryDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyAssignmentSummaryDto>>> Assign(
        [FromRoute] int id, [FromBody] SurveyAssignmentRequestDto request, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyAssignmentSummaryDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => surveyAssignmentService.AssignAsync(id, request, ct),
            SurveyEntityName,
            "ID",
            id,
            "Survey assigned successfully",
            cancellationToken);
    }
}
