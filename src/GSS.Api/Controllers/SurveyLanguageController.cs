using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// A survey's languages: whether it is translated, its primary language and its translated name and description. A
/// survey of a department the caller can't manage is answered like a missing one (404).
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/languages")]
[Produces("application/json")]
public class SurveyLanguageController(
    ISurveyService surveyService,
    ISurveyLanguageService surveyLanguageService,
    IDepartmentAccessScopeProvider scopeProvider) : SurveyScopedControllerBase(surveyService, scopeProvider)
{
    /// <summary>
    /// Gets the survey's language settings and translations.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <returns>The settings, or 404.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<SurveyLanguagesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLanguagesDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLanguagesDto>>> GetLanguages(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<SurveyLanguagesDto>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await GetByIdOrNotFoundAsync(
            id, surveyLanguageService.GetAsync, SurveyEntityName, "Survey languages retrieved successfully", cancellationToken);
    }

    /// <summary>
    /// Replaces the survey's language settings and translations. Switching multi-language off removes the translations.
    /// </summary>
    /// <param name="id">Survey ID.</param>
    /// <param name="updateDto">All language settings.</param>
    /// <returns>204, 400, or 404.</returns>
    [HttpPut]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.Update)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateLanguages(
        [FromRoute] int id, [FromBody] UpdateSurveyLanguagesDto updateDto, CancellationToken cancellationToken)
    {
        if (await RejectSurveyAsync<object>(id, cancellationToken) is { } rejection)
        {
            return rejection;
        }

        return await UpdateOrNotFoundAsync(
            id,
            (surveyId, ct) => surveyLanguageService.UpdateAsync(surveyId, updateDto, ct),
            SurveyEntityName,
            cancellationToken);
    }
}
