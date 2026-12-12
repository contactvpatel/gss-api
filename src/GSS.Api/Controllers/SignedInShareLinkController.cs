using System.Globalization;
using Asp.Versioning;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces.Base;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace GSS.Api.Controllers;

/// <summary>
/// Surveys answered through a signed-in share link. Any signed-in person may answer, with no position or module
/// access needed; the answers are that person's, one response per survey, and can be changed while the survey stays
/// published. An opened survey serves only the person who opened it.
/// </summary>
// Signed-in only through the authentication fallback: no [AllowAnonymous], no [AsmAuthorize], no
// [RequiresCallerHeaders]. The person is the access token's pid, never a route or body value. Not [Idempotent]:
// opening again only makes another short-lived launch, and saves update the person's one response under a lock.
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/share-links")]
[Produces("application/json")]
public class SignedInShareLinkController(IShareLinkLaunchService launchService, IUserContext userContext) : ApiControllerBase
{
    private const string LaunchEntityName = "Survey launch";
    private const string NoPersonMessage = "Sign in to answer this survey.";

    /// <summary>
    /// Opens a signed-in share link for the signed-in person. The survey can be answered for the first time while the
    /// link is open, and answers given before can be changed while the survey stays published.
    /// </summary>
    /// <param name="token">The link's token, from its address.</param>
    /// <returns>The opened survey's key and whether the person already answered; 404 for an unknown, revoked or public link; 409 when the link takes no new answers and the person has none yet.</returns>
    [HttpPost(PublicShareLinkController.TokenRoute + "/launches")]
    [EnableRateLimiting(PublicShareLinkController.OpenPolicy)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<ShareLinkLaunchDto>>> Open([FromRoute] string token, CancellationToken cancellationToken)
    {
        if (PersonId() is not { } personId)
        {
            return UnauthorizedResponse<ShareLinkLaunchDto>(NoPersonMessage);
        }

        var result = await launchService.OpenSignedInAsync(token, personId, cancellationToken);
        if (result.IsSuccess)
        {
            return OkResponse(result.Value, "Survey opened successfully");
        }

        return result.IsConflict
            ? ConflictResponse<ShareLinkLaunchDto>(result.ErrorMessage!)
            : NotFoundResponse<ShareLinkLaunchDto>(PublicShareLinkController.NotFoundMessage);
    }

    /// <summary>
    /// Gets an opened survey with the answers the person saved before.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <returns>The survey to answer, or 404 when it ran out, is another person's, or the survey is no longer published.</returns>
    [HttpGet("launches/{launchKey:guid}/form")]
    [EnableRateLimiting(PublicShareLinkController.OpenPolicy)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLaunchFormDto>>> GetForm([FromRoute] Guid launchKey, CancellationToken cancellationToken)
    {
        if (PersonId() is not { } personId)
        {
            return UnauthorizedResponse<SurveyLaunchFormDto>(NoPersonMessage);
        }

        var result = await launchService.GetSignedInFormAsync(launchKey, personId, cancellationToken);
        return ToResponse(result, "Survey retrieved successfully");
    }

    /// <summary>
    /// Saves the person's answers to an opened survey: the first save makes the person's response, later saves change it.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <param name="request">The answers.</param>
    /// <returns>The saved answers' ID; 400 for answers that do not fit the survey; 404 when the opened survey ran out or the link was revoked; 409 when the survey is no longer published, or the link takes no new answers and the person has none yet.</returns>
    [HttpPut("launches/{launchKey:guid}/response")]
    [EnableRateLimiting(PublicShareLinkController.SavePolicy)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyLaunchSavedDto>>> SaveResponse(
        [FromRoute] Guid launchKey, [FromBody] SaveSurveyLaunchResponseDto request, CancellationToken cancellationToken)
    {
        if (PersonId() is not { } personId)
        {
            return UnauthorizedResponse<SurveyLaunchSavedDto>(NoPersonMessage);
        }

        var result = await launchService.SaveSignedInResponseAsync(launchKey, personId, request, cancellationToken);
        return ToResponse(result, "Survey saved successfully");
    }

    /// <summary>
    /// Downloads an image of the opened survey's design.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <param name="assetId">Image ID.</param>
    /// <returns>The image file, 304, or 404.</returns>
    [HttpGet("launches/{launchKey:guid}/assets/{assetId:int:min(1)}")]
    [EnableRateLimiting(PublicShareLinkController.OpenPolicy)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsset([FromRoute] Guid launchKey, [FromRoute] int assetId, CancellationToken cancellationToken)
    {
        if (PersonId() is not { } personId)
        {
            return UnauthorizedResponse<object>(NoPersonMessage);
        }

        var result = await launchService.GetSignedInAssetAsync(launchKey, personId, assetId, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleNotFound<object>("Design asset", "ID", assetId);
        }

        var image = result.Value;
        Response.Headers.CacheControl = DesignAssetController.CacheControlValue;
        return File(image.Content, image.ContentType, lastModified: null, entityTag: new EntityTagHeaderValue($"\"{image.Sha256}\""));
    }

    /// <summary>The signed-in person (the token's pid), or null when the caller has no numeric person ID.</summary>
    private int? PersonId()
    {
        return int.TryParse(userContext.GetUserId(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null;
    }

    private ActionResult<Response<T>> ToResponse<T>(Result<T> result, string successMessage)
    {
        if (result.IsSuccess)
        {
            return OkResponse(result.Value, successMessage);
        }

        // A conflict is also a failure, so it is mapped first.
        if (result.IsConflict)
        {
            return ConflictResponse<T>(result.ErrorMessage!);
        }

        if (result.IsFailure)
        {
            return BadRequestResponse<T>(result.ErrorMessage!);
        }

        // Never HandleNotFound with the key: the launch key is a credential and that helper logs the identifier.
        return NotFoundResponse<T>(result.ErrorMessage ?? $"{LaunchEntityName} not found");
    }
}
