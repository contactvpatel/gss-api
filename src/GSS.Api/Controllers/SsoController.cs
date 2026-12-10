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
    /// <summary>Exchanges an authorization code using its PKCE verifier.</summary>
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
            : OkResponse(tokens, "Token exchange completed successfully");
    }

    /// <summary>
    /// Renews the access token with a refresh token. Send the current access token in the Authorization header as Bearer token (may be expired).
    /// </summary>
    /// <param name="request">Refresh token in body.</param>
    /// <returns>New access and refresh tokens, or 401.</returns>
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

        // The access token identifies the old cache entries and may be expired. WSO2 verifies the opaque refresh
        // token (required by SsoRenewTokenRequestValidator) as part of the grant.
        if (accessToken is not null && JwtTokenHelper.ParseSignedToken(accessToken, options.Value.Issuer) is not null)
        {
            var authResponse = await ssoService.RenewTokenAsync(accessToken, request.RefreshToken, cancellationToken);

            if (authResponse != null)
            {
                return OkResponse(authResponse, "Token renewed successfully");
            }
        }

        // A missing or malformed access token, or SSO refused the renewal (e.g. expired refresh token): the client must log in again.
        return UnauthorizedResponse<SsoAuthResponse>("Token renewal failed", "The access token is missing or malformed, or the refresh token was refused.");
    }

    /// <summary>Logs out: ends the SSO session of the bearer token and clears the caller's cached data.</summary>
    /// <returns>200, or 401.</returns>
    [HttpPost("logout")]
    [EnableRateLimiting("strict")]
    [ProducesResponseType(typeof(Response<bool>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Response<bool>), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<Response<bool>>> Logout(CancellationToken cancellationToken)
    {
        // Authentication (the fallback policy) stored the validated bearer; never absent here.
        string token = userContext.GetToken() ?? throw new InvalidOperationException("Logout reached without an authenticated bearer token.");
        await ssoService.LogoutAsync(token, userContext.GetUserId(), cancellationToken);
        return OkResponse(true, "Logout completed successfully");
    }
}
