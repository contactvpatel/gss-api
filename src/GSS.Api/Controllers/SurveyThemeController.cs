using Asp.Versioning;
using GSS.Api.Authorization;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GSS.Api.Controllers;

/// <summary>
/// The themes a survey can be designed from: the GSS themes and those of the caller's own and granted departments.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/survey-themes")]
[Produces("application/json")]
public class SurveyThemeController(ISurveyThemeService surveyThemeService, IDepartmentAccessScopeProvider scopeProvider)
    : ApiControllerBase
{
    /// <summary>
    /// Lists the GSS default theme, the other GSS themes, then the themes of the caller's departments.
    /// </summary>
    /// <returns>The themes, each with every design setting.</returns>
    [HttpGet]
    [ClientCache]
    [AsmAuthorize(ModuleCode.Surveys, AccessType.View)]
    [ProducesResponseType(typeof(Response<IReadOnlyList<SurveyThemeDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<Response<IReadOnlyList<SurveyThemeDto>>>> GetAll(CancellationToken cancellationToken)
    {
        if (await scopeProvider.GetScopeAsync(HttpContext, cancellationToken) is not { } scope)
        {
            return ForbiddenResponse<IReadOnlyList<SurveyThemeDto>>("Access denied");
        }

        var themes = await surveyThemeService.GetAvailableAsync(scope.ManageableDepartmentIds, cancellationToken);
        return OkResponse(themes, "Survey themes retrieved successfully");
    }
}
