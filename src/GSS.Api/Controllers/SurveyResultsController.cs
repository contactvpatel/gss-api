using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's results: the answers it has collected, added up. A survey of a department the caller can't manage is
/// answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/results")]
[Produces("application/json")]
public class SurveyResultsController(
    ISurveyService surveyService,
    ISurveyResultsService resultsService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets a survey's response summary: the number of responses and, per question, counts, averages and the latest
    /// answers.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The summary, or 404.</returns>
    [HttpGet("summary")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyResultsSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyResultsSummaryDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyResultsSummaryDto>>> GetSummary(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyResultsSummaryDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, resultsService.GetSummaryAsync, SurveyEntityName, "Survey results summary retrieved successfully", cancellationToken);
    }
}
