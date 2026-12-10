using System.ComponentModel.DataAnnotations;
using Asp.Versioning;
using GSS.Api.Authentication;
using GSS.Api.Models;
using GSS.Api.RateLimiting;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Util.Models;
using GSS.Util.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace GSS.Api.Controllers;

/// <summary>
/// SSOv2 code exchange, token renewal and logout.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Route("api/v{version:apiVersion}/sso")]
[Produces("application/json")]
public class SsoController(ISsoV2Service ssoService, IUserContext userContext, IOptions<SsoV2ServiceOptions> options) : ApiControllerBase
{
    /// <summary>The cookie that holds the refresh token.</summary>
    public const string RefreshCookieName = "__Secure-gss-refresh";

    // Sent only to the SSO endpoints. The route is versioned, so a v2 needs its own path here.
    private const string RefreshCookiePath = "/api/v1/sso";

    /// <summary>
    /// Exchanges an authorization code using its PKCE verifier. The refresh token is set as an HttpOnly cookie, not
    /// returned in the body.
    /// </summary>
    [HttpPost("token")]
    [AllowAnonymous]
    [EnableRateLimiting("strict")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(Response<SsoAuthResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<SsoAuthResponse>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(Response<SsoAuthResponse>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<Response<SsoAuthResponse>>> ExchangeCode(
        [Required, FromHeader(Name = "X-Authorization-Code")] string? code,
        [Required, FromHeader(Name = "X-Code-Verifier")] string? verifier,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(verifier))
        {
            return BadRequestResponse<SsoAuthResponse>("The authorization code and PKCE verifier are required.");
        }

        var tokens = await ssoService.ExchangeCodeAsync(code, verifier, cancellationToken);
        return tokens is null ? UnauthorizedResponse<SsoAuthResponse>("Authorization code refused")
            : SessionResponse(tokens, "Token exchange completed successfully");
    }

    // SSO accepts an expired access token, so it is read from the header, not from authentication, which rejects an
    // expired token. The Authorization header also means another site cannot renew with the cookie alone.

    /// <summary>
    /// Renews the access token with a refresh token. Send the current access token in the Authorization header as Bearer token (may be expired).
    /// The new refresh token is set as an HttpOnly cookie, which later renewals send instead of a body token.
    /// </summary>
    /// <param name="request">Refresh token in body, for the first renewal after sign-in; empty after that.</param>
    /// <returns>A new access token and the refresh cookie, or 401.</returns>
    [HttpPost("renew-token")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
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

        // The refresh cookie, unless the caller sends the token in the body (an API client without the cookie).
        string? refreshToken = string.IsNullOrWhiteSpace(request.RefreshToken) ? Request.Cookies[RefreshCookieName] : request.RefreshToken;

        // The access token identifies the old cache entries and may be expired; garbage never costs an SSO call. WSO2
        // verifies the opaque refresh token as part of the grant.
        if (accessToken is not null && JwtTokenHelper.ParseSignedToken(accessToken, options.Value.Issuer) is not null &&
            !string.IsNullOrWhiteSpace(refreshToken))
        {
            var tokens = await ssoService.RenewTokenAsync(accessToken, refreshToken, cancellationToken);
            if (tokens is not null)
            {
                return SessionResponse(tokens, "Token renewed successfully");
            }
        }

        // A missing or malformed access token, or SSO refused the renewal (e.g. expired refresh token): the client must log in again.
        return UnauthorizedResponse<SsoAuthResponse>("Token renewal failed", "The access token is missing or malformed, or the refresh token was refused.");
    }

    // Anonymous so a missing, rejected or expired token gets this action's 401 rather than the authentication challenge,
    // and the cookie is still deleted; the token and user ID used here are only those the authentication handler
    // validated with SSO.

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
        if (string.IsNullOrWhiteSpace(token))
        {
            return UnauthorizedResponse<bool>("Logout failed", "Logout failed");
        }

        await ssoService.LogoutAsync(token, userContext.GetUserId(), cancellationToken);
        return OkResponse(true, "Logout completed successfully");
    }

    /// <summary>Sets the refresh token as the HttpOnly cookie and answers the other tokens without it.</summary>
    private OkObjectResult SessionResponse(SsoAuthResponse tokens, string message)
    {
        // Infrastructure never answers a session without one (a missing token is an SSO failure, 502).
        string refreshToken = tokens.RefreshToken ?? throw new InvalidOperationException("SSO answered without a refresh token.");
        Response.Cookies.Append(RefreshCookieName, refreshToken, RefreshCookieOptions());
        return OkResponse(tokens with { RefreshToken = null }, message);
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
