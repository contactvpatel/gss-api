using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// How a survey looks: its theme, the settings it changes and its thank-you page. A survey of a department the caller
/// can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/design")]
[Produces("application/json")]
public class SurveyDesignController(
    ISurveyService surveyService,
    ISurveyDesignService surveyDesignService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets the survey's design. A survey whose design was never saved gets the GSS default design.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The design, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyDesignDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyDesignDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyDesignDto>>> GetDesign(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyDesignDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyDesignService.GetAsync, SurveyEntityName, "Survey design retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Creates or replaces the survey's design. A setting the theme locks can't be changed.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="saveDto">The whole design.</param>
    /// <returns>204, 400, 404, or 409.</returns>
    [HttpPut]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SaveDesign(
        [FromRoute] int id, [FromBody] SaveSurveyDesignDto saveDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            id,
            (surveyId, ct) => surveyDesignService.SaveAsync(surveyId, saveDto, ct),
            SurveyEntityName,
            cancellationToken);
    }

    /// <summary>
    /// Lists the survey's design history, newest first: one version per save that changed the design, at most 50.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The versions, or 404.</returns>
    [HttpGet("versions")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyDesignVersionSummaryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyDesignVersionSummaryDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyDesignVersionSummaryDto>>>> ListDesignVersions(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<IReadOnlyList<SurveyDesignVersionSummaryDto>>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyDesignService.ListVersionsAsync, SurveyEntityName, "Survey design history retrieved successfully",
            cancellationToken);
    }

    /// <summary>
    /// Gets one version of the survey's design, whole, to show it again or save it as the design.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="versionId">Version ID.</param>
    /// <returns>The version, or 404.</returns>
    [HttpGet("versions/{versionId:int:min(1)}")]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyDesignVersionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyDesignVersionDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyDesignVersionDto>>> GetDesignVersion(
        [FromRoute] int id, [FromRoute] int versionId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyDesignVersionDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => surveyDesignService.GetVersionAsync(id, versionId, ct),
            "Survey design version",
            "ID",
            versionId,
            "Survey design version retrieved successfully",
            cancellationToken);
    }
}
