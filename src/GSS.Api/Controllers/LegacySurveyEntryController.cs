using Asp.Versioning;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace GSS.Api.Controllers;

/// <summary>
/// Surveys opened from old EMS and ERS survey links, answered without signing in as the old survey page was: the link
/// says who answers and for which event, and the launch keeps that for the save. Every action answers 404 while the
/// legacy survey entry is switched off.
/// </summary>
// The legacy survey entry's only HTTP surface: every anonymous launch route is here, under survey-launches/legacy, so
// retiring the entry deletes this controller (and LegacySurveyEntryService) without touching host launches, which get
// their own signed-in controller. Not [Idempotent]: opening calls MIS, which never runs inside a Unit of Work, and a
// repeated save updates the same response under a lock.
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/survey-launches/legacy")]
[Produces("application/json")]
[AllowAnonymous]
public class LegacySurveyEntryController(ILegacySurveyEntryService entryService) : ApiControllerBase
{
    /// <summary>Rate limit policy of opening a survey from a link.</summary>
    public const string LegacyEntryPolicy = "legacy-entry";

    private const string EntityName = "Survey launch";

    /// <summary>
    /// Opens a survey from an old survey link: reads the link's query (decrypting an ERS link), and returns the survey
    /// with the answers saved before and the launch to save with.
    /// </summary>
    /// <param name="request">The survey ID, the link's format and its query string as received.</param>
    /// <returns>The survey to answer, 400 when the link cannot be read, or 404.</returns>
    [HttpPost]
    [EnableRateLimiting(LegacyEntryPolicy)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLaunchFormDto>>> CreateLegacy(
        [FromBody] CreateLegacySurveyLaunchDto request, CancellationToken cancellationToken)
    {
        var result = await entryService.OpenAsync(request, cancellationToken);
        return ToResponse(result, "Survey", request.SurveyId, "Survey opened successfully");
    }

    /// <summary>
    /// Gets an opened survey again, with the answers saved so far.
    /// </summary>
    /// <param name="launchId">Launch ID.</param>
    /// <returns>The survey to answer, or 404 when the launch ran out.</returns>
    [HttpGet("{launchId:guid}/form")]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLaunchFormDto>>> GetForm([FromRoute] Guid launchId, CancellationToken cancellationToken)
    {
        var result = await entryService.GetFormAsync(launchId, cancellationToken);
        return ToResponse(result, EntityName, launchId, "Survey retrieved successfully");
    }

    /// <summary>
    /// Saves the answers of an opened survey and tells the application that opened it.
    /// </summary>
    /// <param name="launchId">Launch ID.</param>
    /// <param name="request">The answers.</param>
    /// <returns>The saved answers' ID, 400 for a read-only survey or answers that do not fit it, or 404 when the launch ran out.</returns>
    [HttpPut("{launchId:guid}/response")]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLaunchSavedDto>>> SaveResponse(
        [FromRoute] Guid launchId, [FromBody] SaveSurveyLaunchResponseDto request, CancellationToken cancellationToken)
    {
        var result = await entryService.SaveResponseAsync(launchId, request, cancellationToken);
        return ToResponse(result, EntityName, launchId, "Survey saved successfully");
    }

    /// <summary>
    /// Downloads an image of the opened survey's design.
    /// </summary>
    /// <param name="launchId">Launch ID.</param>
    /// <param name="assetId">Image ID.</param>
    /// <returns>The image file, 304, or 404.</returns>
    [HttpGet("{launchId:guid}/assets/{assetId:int:min(1)}")]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsset([FromRoute] Guid launchId, [FromRoute] int assetId, CancellationToken cancellationToken)
    {
        var result = await entryService.GetAssetAsync(launchId, assetId, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleNotFound<object>("Design asset", "ID", assetId);
        }

        var image = result.Value;
        Response.Headers.CacheControl = DesignAssetController.CacheControlValue;
        return File(image.Content, image.ContentType, lastModified: null, entityTag: new EntityTagHeaderValue($"\"{image.Sha256}\""));
    }

    private ActionResult<Response<T>> ToResponse<T>(Result<T> result, string entityName, object id, string successMessage)
    {
        if (result.IsSuccess)
        {
            return OkResponse(result.Value, successMessage);
        }

        if (result.IsFailure)
        {
            return BadRequestResponse<T>(result.ErrorMessage!);
        }

        if (result.IsConflict)
        {
            return ConflictResponse<T>(result.ErrorMessage!);
        }

        return result.ErrorMessage is null ? HandleNotFound<T>(entityName, "ID", id) : NotFoundResponse<T>(result.ErrorMessage);
    }
}
