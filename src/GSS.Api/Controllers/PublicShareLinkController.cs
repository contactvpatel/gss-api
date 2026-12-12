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
/// Share links as anyone holding one sees them, without signing in: what a link opens and whether it takes answers
/// now, and surveys opened through a public link after a CAPTCHA, each opening answered once.
/// </summary>
// Every anonymous share-link route lives here; the signed-in routes are in SignedInShareLinkController. The token is
// the credential: it is never logged, and a 404 never repeats it. A public launch serves only these routes, and a
// signed-in launch never does. Not [Idempotent]: opening calls the CAPTCHA provider, which never runs inside a Unit of
// Work, and a save is single-use by itself.
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/share-links")]
[Produces("application/json")]
[AllowAnonymous]
public class PublicShareLinkController(IShareLinkLaunchService launchService) : ApiControllerBase
{
    /// <summary>Rate limit policy of opening a link, per client IP.</summary>
    public const string OpenPolicy = "share-link-open";

    /// <summary>Rate limit policy of saving answers through a link.</summary>
    public const string SavePolicy = "share-link-save";

    /// <summary>
    /// A token route value: exactly 22 base64url characters, so anything else is 404 before a lookup. The regex is
    /// ^[A-Za-z0-9_-]{22}\z (\z, not $, which also accepts a trailing newline); brackets are doubled for
    /// attribute-route token replacement and braces for the route parser.
    /// </summary>
    public const string TokenRoute = "{token:regex(^[[A-Za-z0-9_-]]{{22}}\\z)}";

    /// <summary>The 404 message of a link: never names the token.</summary>
    internal const string NotFoundMessage = "Share link not found";

    private const string LaunchEntityName = "Survey launch";

    /// <summary>
    /// Any anonymous GET or POST under share-links that no other route took, a malformed token above all. Without it
    /// the fallback authentication policy would answer such a caller 401 and so tell a probe nothing about the token
    /// shape; this answers the same 404 as an unknown link. Constrained and literal routes outrank a catch-all, so it
    /// shadows no real route.
    /// </summary>
    [HttpGet("{**rest}")]
    [HttpPost("{**rest}")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [EnableRateLimiting(OpenPolicy)]
    public ActionResult<Response<object>> NoSuchRoute() => NotFoundResponse<object>(NotFoundMessage);

    /// <summary>
    /// Shows what a share link opens before answering: the survey's name, who may answer and whether new answers are
    /// taken now.
    /// </summary>
    /// <param name="token">The link's token, from its address.</param>
    /// <returns>The link's survey and state, or 404 when the link is unknown, revoked, or its survey is not published.</returns>
    [HttpGet(TokenRoute)]
    [EnableRateLimiting(OpenPolicy)]
    [ProducesResponseType(typeof(Response<ShareLinkInfoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<ShareLinkInfoDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<ShareLinkInfoDto>>> GetInfo([FromRoute] string token, CancellationToken cancellationToken)
    {
        var result = await launchService.GetInfoAsync(token, cancellationToken);
        return result.IsSuccess
            ? OkResponse(result.Value, "Share link retrieved successfully")
            : NotFoundResponse<ShareLinkInfoDto>(NotFoundMessage);
    }

    /// <summary>
    /// Opens a public share link after the CAPTCHA on its page. Each opening can save one response.
    /// </summary>
    /// <param name="token">The link's token, from its address.</param>
    /// <param name="request">The CAPTCHA token the page received.</param>
    /// <returns>The opened survey's key and when it runs out; 400 when the CAPTCHA was not accepted; 404 for an unknown, revoked or signed-in link; 409 when the link takes no new answers now; 503 when the CAPTCHA service cannot be reached.</returns>
    [HttpPost(TokenRoute + "/public-launches")]
    [EnableRateLimiting(OpenPolicy)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(Response<ShareLinkLaunchDto>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<Response<ShareLinkLaunchDto>>> OpenPublic(
        [FromRoute] string token, [FromBody] OpenPublicShareLinkDto request, CancellationToken cancellationToken)
    {
        // After the forwarded-headers middleware, so the client's address from a trusted proxy, not the proxy's.
        var address = HttpContext.Connection.RemoteIpAddress;
        string? clientIp = address is null ? null : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        var result = await launchService.OpenPublicAsync(token, request.CaptchaToken, clientIp, cancellationToken);
        if (result.IsSuccess)
        {
            return OkResponse(result.Value, "Survey opened successfully");
        }

        // A conflict is also a failure, so it is mapped first.
        if (result.IsConflict)
        {
            return ConflictResponse<ShareLinkLaunchDto>(result.ErrorMessage!);
        }

        return result.IsFailure
            ? BadRequestResponse<ShareLinkLaunchDto>(result.ErrorMessage!)
            : NotFoundResponse<ShareLinkLaunchDto>(NotFoundMessage);
    }

    /// <summary>
    /// Gets a survey opened through a public link.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <returns>The survey to answer, or 404 when it ran out, the link was revoked or the survey is no longer published.</returns>
    [HttpGet("public-launches/{launchKey:guid}/form")]
    [EnableRateLimiting(OpenPolicy)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchFormDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Response<SurveyLaunchFormDto>>> GetPublicForm([FromRoute] Guid launchKey, CancellationToken cancellationToken)
    {
        var result = await launchService.GetPublicFormAsync(launchKey, cancellationToken);
        return ToResponse(result, "Survey retrieved successfully");
    }

    /// <summary>
    /// Saves the answers of a survey opened through a public link. Each opening saves one response.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <param name="request">The answers.</param>
    /// <returns>The saved answers' ID; 400 for answers that do not fit the survey; 404 when the opened survey ran out or the link was revoked; 409 when these answers were already submitted, the link takes no new answers now, or the survey is no longer published.</returns>
    [HttpPut("public-launches/{launchKey:guid}/response")]
    [EnableRateLimiting(SavePolicy)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(Response<SurveyLaunchSavedDto>), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Response<SurveyLaunchSavedDto>>> SavePublicResponse(
        [FromRoute] Guid launchKey, [FromBody] SaveSurveyLaunchResponseDto request, CancellationToken cancellationToken)
    {
        var result = await launchService.SavePublicResponseAsync(launchKey, request, cancellationToken);
        return ToResponse(result, "Survey saved successfully");
    }

    /// <summary>
    /// Downloads an image of the design of a survey opened through a public link.
    /// </summary>
    /// <param name="launchKey">The opened survey's key.</param>
    /// <param name="assetId">Image ID.</param>
    /// <returns>The image file, 304, or 404.</returns>
    [HttpGet("public-launches/{launchKey:guid}/assets/{assetId:int:min(1)}")]
    [EnableRateLimiting(OpenPolicy)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType(typeof(Response<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPublicAsset([FromRoute] Guid launchKey, [FromRoute] int assetId, CancellationToken cancellationToken)
    {
        var result = await launchService.GetPublicAssetAsync(launchKey, assetId, cancellationToken);
        if (!result.IsSuccess)
        {
            return HandleNotFound<object>("Design asset", "ID", assetId);
        }

        var image = result.Value;
        Response.Headers.CacheControl = DesignAssetController.CacheControlValue;
        return File(image.Content, image.ContentType, lastModified: null, entityTag: new EntityTagHeaderValue($"\"{image.Sha256}\""));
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
