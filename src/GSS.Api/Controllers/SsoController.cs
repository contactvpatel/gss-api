using Asp.Versioning;
using GSS.Api.Authentication;
using GSS.Api.Models;
using GSS.Api.RateLimiting;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Util.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GSS.Api.Controllers;

/// <summary>
/// SSO endpoints: token renewal and logout.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/sso")]
[Produces("application/json")]
public class SsoController(ISsoService ssoService, IUserContext userContext) : ApiControllerBase
{
    /// <summary>The cookie that holds the refresh token.</summary>
    public const string RefreshCookieName = "__Secure-gss-refresh";

    // Sent only to the SSO endpoints. The route is versioned, so a v2 needs its own path here.
    private const string RefreshCookiePath = "/api/v1/sso";

    // SSO accepts an expired access token and checks both tokens, so it is read from the header, not from
    // authentication, which rejects an expired token. The Authorization header also means another site cannot renew
    // with the cookie alone.

    /// <summary>
    /// Renews the access token with a refresh token. Send the current access token in the Authorization header as Bearer token (may be expired).
    /// The new refresh token is set as an HttpOnly cookie, which later renewals send instead of a body token.
    /// </summary>
    /// <param name="request">Refresh token in body, for the first renewal after sign-in; empty after that.</param>
    /// <returns>A new access token and the refresh cookie, or 401.</returns>
    [HttpPost("renew-token")]
    [AllowAnonymous]
    [ReadsBearerToken]
    [EnableRateLimiting(RenewTokenPartitionKeyResolver.PolicyName)]
    [ProducesResponseType(typeof(Response<SsoAuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SsoAuthResponse>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<Response<SsoAuthResponse>>> RenewToken(
        [FromBody] SsoRenewTokenRequest request,
        CancellationToken cancellationToken)
    {
        string? accessToken = JwtTokenHelper.ExtractBearerToken(Request.Headers.Authorization.FirstOrDefault());

        // The body first: it carries the token of a sign-in just made, newer than any cookie left behind.
        string? refreshToken = string.IsNullOrWhiteSpace(request.RefreshToken) ? Request.Cookies[RefreshCookieName] : request.RefreshToken;

        // JWT-shaped only, so garbage never costs an SSO call; SSO decides whether it is genuine.
        // Validate both tokens are present and shaped before calling service, avoiding ArgumentException (which maps to 500).
        if (!string.IsNullOrWhiteSpace(accessToken) && JwtTokenHelper.ParseToken(accessToken) is not null && !string.IsNullOrWhiteSpace(refreshToken))
        {
            var authResponse = await ssoService.RenewTokenAsync(accessToken, refreshToken, cancellationToken);

            if (authResponse?.RefreshToken is { } renewed)
            {
                Response.Cookies.Append(RefreshCookieName, renewed, RefreshCookieOptions());
                return OkResponse(authResponse with { RefreshToken = null }, "Token renewed successfully");
            }
        }

        // Missing or malformed tokens, or SSO refused the renewal (e.g. expired refresh token): the client must log in again.
        return UnauthorizedResponse<SsoAuthResponse>("Token renewal failed", "The access token or refresh token is missing, malformed or was refused.");
    }

    // Anonymous so a missing, rejected or expired token gets this action's 401 rather than the authentication challenge;
    // the token and user ID used here are only those the authentication handler validated with SSO.

    /// <summary>Logs out: ends the SSO session of the bearer token and clears the caller's cached data.</summary>
    /// <returns>200, or 401.</returns>
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting("strict")]
    [ProducesResponseType(typeof(Response<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<bool>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<Response<bool>>> Logout(CancellationToken cancellationToken)
    {
        // Whatever SSO answers: the browser is signing out. Only with a bearer header, which another site cannot add
        // without a preflight, so it cannot sign the user out with a posted form.
        if (JwtTokenHelper.ExtractBearerToken(Request.Headers.Authorization.FirstOrDefault()) is not null)
        {
            Response.Cookies.Delete(RefreshCookieName, RefreshCookieOptions());
        }

        string? token = userContext.GetToken();
        if (!string.IsNullOrWhiteSpace(token) && await ssoService.LogoutAsync(token, userContext.GetUserId(), cancellationToken))
        {
            return OkResponse(true, "Logout completed successfully");
        }

        return UnauthorizedResponse<bool>("Logout failed", "Logout failed");
    }

    /// <summary>No expiry, so the cookie ends with the browser session.</summary>
    private static CookieOptions RefreshCookieOptions()
    {
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            IsEssential = true
        };
    }
}
