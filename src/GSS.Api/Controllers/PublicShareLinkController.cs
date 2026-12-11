using Asp.Versioning;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GSS.Api.Controllers;

/// <summary>
/// Share links as anyone holding one sees them, without signing in: what a link opens and whether it takes answers now.
/// </summary>
// Every anonymous share-link route lives here; the signed-in routes are in SignedInShareLinkController. The token is
// the credential: it is never logged, and a 404 never repeats it.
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
}
