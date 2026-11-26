using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A Karyakar Report survey's coverage: the regions, centers and zones it is run for. A survey of a department the
/// caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/coverage")]
[Produces("application/json")]
public class SurveyCoverageController(
    ISurveyService surveyService,
    ISurveyCoverageService surveyCoverageService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    private const string RowEntityName = "Coverage row";

    /// <summary>
    /// Lists the survey's coverage rows with their names.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The coverage, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyCoverageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyCoverageDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyCoverageDto>>> GetCoverage(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyCoverageDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyCoverageService.GetAsync, SurveyEntityName, "Survey coverage retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Gets what coverage can be picked from, narrowed by what is already picked.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="selection">What is picked so far.</param>
    /// <returns>The picker lists, 400, 404, or 409 (no usable schedule).</returns>
    // A POST that only reads: hundreds of picks do not fit a URL. Not [Idempotent], as it writes nothing.
    [HttpPost("options")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyCoverageOptionsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyCoverageOptionsDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyCoverageOptionsDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyCoverageOptionsDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyCoverageOptionsDto>>> GetOptions(
        [FromRoute] int id, [FromBody] SurveyCoverageSelectionDto selection, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyCoverageOptionsDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => surveyCoverageService.GetOptionsAsync(id, selection, ct),
            SurveyEntityName,
            "ID",
            id,
            "Coverage options retrieved successfully",
            cancellationToken);
    }

    /// <summary>
    /// Adds the coverage rows of a selection. Rows the survey already has are skipped, so a request can be repeated.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="selection">What to cover; a missing or empty list means every one.</param>
    /// <returns>200 with the added and skipped counts, 400, 404, or 409.</returns>
    // Not [Idempotent]: the rows are built from MIS data, and skipping existing rows already makes a retry harmless.
    [HttpPost]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(typeof(Response<SurveyCoverageAddedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyCoverageAddedDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyCoverageAddedDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyCoverageAddedDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyCoverageAddedDto>>> AddCoverage(
        [FromRoute] int id, [FromBody] SurveyCoverageSelectionDto selection, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyCoverageAddedDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByPropertyOrNotFoundAsync(
            ct => surveyCoverageService.AddAsync(id, selection, ct),
            SurveyEntityName,
            "ID",
            id,
            "Coverage added successfully",
            cancellationToken);
    }

    /// <summary>
    /// Deletes one coverage row.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="surveyEntityId">ID of the coverage row on this survey.</param>
    /// <returns>204 (also when already deleted), 404, or 409.</returns>
    [HttpDelete("{surveyEntityId:int:min(1)}")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCoverage(
        [FromRoute] int id, [FromRoute] int surveyEntityId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await DeleteOrNotFoundAsync(
            surveyEntityId,
            (rowId, ct) => surveyCoverageService.DeleteAsync(id, rowId, ct),
            RowEntityName,
            cancellationToken);
    }
}
