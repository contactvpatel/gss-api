using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// Exports a survey's responses as an Excel or CSV file, one row per response and one column per question: downloaded
/// at once for a smaller survey, or prepared in the background and downloaded from the caller's exports. An anonymous
/// response names no one. A survey of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/responses")]
[Produces("application/json")]
public class SurveyResponseExportsController(
    ISurveyService surveyService,
    ISurveyResponseExportService exportService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    private const string ExportEntityName = "Response export";
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Downloads every response of a survey as one file, built now. For surveys of up to 5,000 responses.</summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="query">File format: xlsx or csv.</param>
    /// <returns>The file, 400, 404, or 409 when the survey has too many responses to download at once.</returns>
    [HttpGet("export")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, XlsxContentType, "text/csv")]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Export([FromRoute] int id, [FromQuery] SurveyExportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        var result = await exportService.ExportNowAsync(id, query.Format!, cancellationToken);
        return (IActionResult?)FailureResponseOrNull(result, SurveyEntityName, id)
            ?? File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    /// <summary>Lists the caller's exports of a survey, with how many responses it has and the export limits.</summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The exports, or 404.</returns>
    [HttpGet("exports")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyExportsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyExportsDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyExportsDto>>> GetExports([FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyExportsDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(id, exportService.ListAsync, SurveyEntityName, "Response exports retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Prepares an export of a survey's responses in the background. The caller's export of the same format still being
    /// prepared is returned instead of a second one.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="createDto">File format: xlsx or csv.</param>
    /// <returns>202 with the export, 400, 404, or 409 when the survey has too many responses to export.</returns>
    [HttpPost("exports")]
    [Idempotent]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyExportDto>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Response<SurveyExportDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyExportDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyExportDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyExportDto>>> CreateExport(
        [FromRoute] int id, [FromBody] CreateSurveyExportDto createDto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(createDto);
        if (await RejectSurveyAsync<SurveyExportDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        var result = await exportService.QueueAsync(id, createDto.Format!, cancellationToken);
        if (FailureResponseOrNull(result, SurveyEntityName, id) is { } failure)
        {
            return failure;
        }

        return StatusCode(StatusCodes.Status202Accepted, Response<SurveyExportDto>.Success(result.Value, "Response export queued"));
    }

    /// <summary>Downloads the file of one of the caller's ready exports.</summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="exportId">Export ID.</param>
    /// <returns>The file, or 404 when it is not the caller's, not ready, or deleted.</returns>
    [HttpGet("exports/{exportId:int:min(1)}/file")]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, XlsxContentType, "text/csv")]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExportFile([FromRoute] int id, [FromRoute] int exportId, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        var result = await exportService.GetFileAsync(id, exportId, cancellationToken);
        return (IActionResult?)FailureResponseOrNull(result, ExportEntityName, exportId)
            ?? File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }
}
