using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's individual responses, for its owners: who answered and when, and each response's answers. An anonymous
/// response names no one. A survey of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/responses")]
[Produces("application/json")]
public class SurveyResponsesController(
    ISurveyService surveyService,
    ISurveyResponsesService responsesService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    private const string ResponseEntityName = "Survey response";

    /// <summary>Gets a page of a survey's respondents, in the order their responses arrived.</summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="query">Page (from 1) and page size (1-100, default 50).</param>
    /// <returns>The page, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyResponsePageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyResponsePageDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyResponsePageDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyResponsePageDto>>> GetPage(
        [FromRoute] int id, [FromQuery] SurveyResponsesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RejectSurveyAsync<SurveyResponsePageDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id,
            (surveyId, ct) => responsesService.GetPageAsync(surveyId, query.Page, query.PageSize, ct),
            SurveyEntityName,
            "Survey responses retrieved successfully",
            cancellationToken);
    }

    /// <summary>Gets one response of a survey: who answered and when, its place among the responses, and its answers.</summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="responseId">Response ID.</param>
    /// <returns>The response, or 404.</returns>
    [HttpGet("{responseId:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyResponseDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyResponseDetailDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyResponseDetailDto>>> Get(
        [FromRoute] int id, [FromRoute] int responseId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyResponseDetailDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            responseId,
            (surveyResponseId, ct) => responsesService.GetAsync(id, surveyResponseId, ct),
            ResponseEntityName,
            "Survey response retrieved successfully",
            cancellationToken);
    }
}
