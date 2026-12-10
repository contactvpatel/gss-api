using FluentAssertions;
using GSS.Api.Controllers;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Core.Interfaces.Base;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;
using ISsoV2Service = GSS.Business.Services.Interfaces.ISsoV2Service;

namespace GSS.UnitTests.API.Controllers;

/// <summary>
/// Unit tests for SsoController.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SsoControllerTests
{
    private readonly Mock<ISsoV2Service> _mockSsoV2Service = new();
    private readonly Mock<IUserContext> _mockUserContext = new();
    private readonly SsoController _controller;

    public SsoControllerTests()
    {
        _controller = new SsoController(_mockSsoV2Service.Object, _mockUserContext.Object,
            Microsoft.Extensions.Options.Options.Create(new GSS.Util.Models.SsoV2ServiceOptions { Issuer = TestJwt.Issuer }))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    /// <summary>Renew reads the access token from the Authorization header, not from authentication.</summary>
    private void SetBearer(string? token)
    {
        _controller.HttpContext.Request.Headers.Authorization = token is null ? default : $"Bearer {token}";
    }

    private static string AccessToken(DateTime? expires = null)
    {
        var expiry = expires ?? DateTime.UtcNow.AddHours(1);
        return TestJwt.CreateSigned(new Dictionary<string, object> { ["pid"] = "42" }, expires: expiry, notBefore: expiry.AddHours(-2));
    }

    #region RenewToken Tests

    [Fact]
    public async Task RenewToken_ValidTokens_ReturnsOk()
    {
        // Arrange
        string accessToken = AccessToken();
        const string refreshToken = "valid-refresh-token";
        SsoRenewTokenRequest request = new SsoRenewTokenRequest { RefreshToken = refreshToken };
        SsoAuthResponse authResponse = new SsoAuthResponse
        {
            AccessToken = "new-access-token",
            RefreshToken = "new-refresh-token"
        };

        SetBearer(accessToken);
        _mockSsoV2Service
            .Setup(s => s.RenewTokenAsync(accessToken, refreshToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(authResponse);

        // Act
        var result = await _controller.RenewToken(request, CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>();
        OkObjectResult? okResult = result.Result as OkObjectResult;
        Response<SsoAuthResponse>? response = okResult!.Value as Response<SsoAuthResponse>;
        response!.Data.Should().NotBeNull();
        response.Data!.AccessToken.Should().Be("new-access-token");
        response.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task RenewToken_MissingAccessToken_ReturnsUnauthorized()
    {
        // Arrange
        const string refreshToken = "valid-refresh-token";
        SsoRenewTokenRequest request = new SsoRenewTokenRequest { RefreshToken = refreshToken };

        SetBearer(null);

        // Act
        var result = await _controller.RenewToken(request, CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        UnauthorizedObjectResult? unauthorizedResult = result.Result as UnauthorizedObjectResult;
        Response<SsoAuthResponse>? response = unauthorizedResult!.Value as Response<SsoAuthResponse>;
        response!.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task RenewToken_InvalidTokens_ReturnsUnauthorized()
    {
        // Arrange
        string accessToken = AccessToken();
        const string refreshToken = "invalid-refresh-token";
        SsoRenewTokenRequest request = new SsoRenewTokenRequest { RefreshToken = refreshToken };

        SetBearer(accessToken);
        _mockSsoV2Service
            .Setup(s => s.RenewTokenAsync(accessToken, refreshToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync((SsoAuthResponse?)null);

        // Act
        var result = await _controller.RenewToken(request, CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        UnauthorizedObjectResult? unauthorizedResult = result.Result as UnauthorizedObjectResult;
        Response<SsoAuthResponse>? response = unauthorizedResult!.Value as Response<SsoAuthResponse>;
        response!.Succeeded.Should().BeFalse();
    }

    /// <summary>The usual case: SSO renews with an expired access token, which authentication would reject.</summary>
    [Fact]
    public async Task RenewToken_ExpiredAccessToken_IsSentToSso()
    {
        string expired = AccessToken(DateTime.UtcNow.AddHours(-1));
        SetBearer(expired);
        _mockSsoV2Service
            .Setup(s => s.RenewTokenAsync(expired, "refresh", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SsoAuthResponse { AccessToken = "new", RefreshToken = "new-refresh" });

        var result = await _controller.RenewToken(new SsoRenewTokenRequest { RefreshToken = "refresh" }, CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
        _mockUserContext.Verify(u => u.GetToken(), Times.Never, "the validated token is null for an expired one");
    }

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("a.b")]
    public async Task RenewToken_MalformedAccessToken_Returns401WithoutCallingSso(string token)
    {
        SetBearer(token);

        var result = await _controller.RenewToken(new SsoRenewTokenRequest { RefreshToken = "refresh" }, CancellationToken.None);

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _mockSsoV2Service.Verify(s => s.RenewTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>The new refresh token goes where script cannot read it, and only there.</summary>
    [Fact]
    public async Task RenewToken_PutsTheNewRefreshTokenInAnHttpOnlyCookie_NotInTheBody()
    {
        SetupRenewal("old-refresh", "new-refresh");

        var result = await _controller.RenewToken(new SsoRenewTokenRequest { RefreshToken = "old-refresh" }, CancellationToken.None);

        var response = (Response<SsoAuthResponse>)((OkObjectResult)result.Result!).Value!;
        response.Data!.RefreshToken.Should().BeNull();
        string cookie = _controller.HttpContext.Response.Headers.SetCookie.ToString();
        cookie.Should().StartWith($"{SsoController.RefreshCookieName}=new-refresh;");
        cookie.ToLowerInvariant().Should().ContainAll("httponly", "secure", "samesite=strict", "path=/api/v1/sso")
            .And.NotContain("expires=", "it ends with the browser session");
    }

    [Fact]
    public async Task RenewToken_SetsTheCookieAtTheConfiguredPublicPath()
    {
        SsoController controller = new(_mockSsoV2Service.Object, _mockUserContext.Object,
            Microsoft.Extensions.Options.Options.Create(new GSS.Util.Models.SsoV2ServiceOptions { Issuer = TestJwt.Issuer, RefreshCookiePath = "/gss/api/v1/sso" }))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        string accessToken = AccessToken();
        controller.HttpContext.Request.Headers.Authorization = $"Bearer {accessToken}";
        _mockSsoV2Service
            .Setup(s => s.RenewTokenAsync(accessToken, "old-refresh", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SsoAuthResponse { AccessToken = "new-access", RefreshToken = "new-refresh" });

        await controller.RenewToken(new SsoRenewTokenRequest { RefreshToken = "old-refresh" }, CancellationToken.None);

        controller.HttpContext.Response.Headers.SetCookie.ToString().ToLowerInvariant().Should().Contain("path=/gss/api/v1/sso");
    }

    [Fact]
    public async Task RenewToken_WithoutABodyToken_UsesTheCookie()
    {
        SetupRenewal("cookie-refresh", "new-refresh");
        _controller.HttpContext.Request.Headers.Cookie = $"{SsoController.RefreshCookieName}=cookie-refresh";

        var result = await _controller.RenewToken(new SsoRenewTokenRequest(), CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    /// <summary>An API client that sends the token in the body means that one, not a cookie left behind.</summary>
    [Fact]
    public async Task RenewToken_BodyTokenWinsOverTheCookie()
    {
        SetupRenewal("body-refresh", "new-refresh");
        _controller.HttpContext.Request.Headers.Cookie = $"{SsoController.RefreshCookieName}=cookie-refresh";

        var result = await _controller.RenewToken(new SsoRenewTokenRequest { RefreshToken = "body-refresh" }, CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task RenewToken_NoRefreshTokenAnywhere_Returns401WithoutCallingSso()
    {
        SetBearer(AccessToken());

        var result = await _controller.RenewToken(new SsoRenewTokenRequest(), CancellationToken.None);

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _mockSsoV2Service.Verify(s => s.RenewTokenAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void SetupRenewal(string sent, string returned)
    {
        string accessToken = AccessToken();
        SetBearer(accessToken);
        _mockSsoV2Service
            .Setup(s => s.RenewTokenAsync(accessToken, sent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SsoAuthResponse { AccessToken = "new-access", RefreshToken = returned });
    }

    #endregion

    #region Logout Tests

    [Fact]
    public async Task Logout_ValidToken_ReturnsOk()
    {
        // Arrange
        const string token = "valid-token";
        const string userId = "user-123";

        _mockUserContext.Setup(u => u.GetToken()).Returns(token);
        _mockUserContext.Setup(u => u.GetUserId()).Returns(userId);
        _mockSsoV2Service
            .Setup(s => s.LogoutAsync(token, userId, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _controller.Logout(CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>();
        OkObjectResult? okResult = result.Result as OkObjectResult;
        Response<bool>? response = okResult!.Value as Response<bool>;
        response!.Data.Should().BeTrue();
        response.Succeeded.Should().BeTrue();
        // The authenticated caller's ID goes to the service, which clears that user's cached positions.
        _mockSsoV2Service.Verify(s => s.LogoutAsync(token, userId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Anonymous, so a missing or refused token gets this 401 (and the cookie is still deleted).</summary>
    [Fact]
    public async Task Logout_WithoutAuthenticatedToken_Returns401WithoutCallingSso()
    {
        _mockUserContext.Setup(u => u.GetToken()).Returns((string?)null);

        var result = await _controller.Logout(CancellationToken.None);

        result.Result.Should().BeOfType<UnauthorizedObjectResult>();
        _mockSsoV2Service.Verify(s => s.LogoutAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Logout_DeletesTheRefreshCookie()
    {
        SetBearer("valid-token");
        _mockUserContext.Setup(u => u.GetToken()).Returns("valid-token");
        _mockSsoV2Service
            .Setup(s => s.LogoutAsync("valid-token", It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        await _controller.Logout(CancellationToken.None);

        AssertRefreshCookieDeleted();
    }

    /// <summary>Cleared whatever SSO answers: the browser is signing out either way.</summary>
    [Fact]
    public async Task Logout_SsoFails_StillDeletesTheRefreshCookie()
    {
        SetBearer("valid-token");
        _mockUserContext.Setup(u => u.GetToken()).Returns("valid-token");
        _mockSsoV2Service
            .Setup(s => s.LogoutAsync("valid-token", It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new GSS.Core.Exceptions.ExternalServiceException("SsoV2Service", GSS.Core.Exceptions.ExternalServiceFailure.Unavailable, "circuit open"));

        Func<Task> act = () => _controller.Logout(CancellationToken.None);

        await act.Should().ThrowAsync<GSS.Core.Exceptions.ExternalServiceException>();
        AssertRefreshCookieDeleted();
    }

    private void AssertRefreshCookieDeleted()
    {
        _controller.HttpContext.Response.Headers.SetCookie.ToString().Should()
            .StartWith($"{SsoController.RefreshCookieName}=;")
            .And.Contain("expires=Thu, 01 Jan 1970");
    }

    /// <summary>An expired token is refused by authentication, but its sign-out must still end the cookie.</summary>
    [Fact]
    public async Task Logout_RefusedToken_StillDeletesTheRefreshCookie()
    {
        SetBearer("expired-token");

        await _controller.Logout(CancellationToken.None);

        _controller.HttpContext.Response.Headers.SetCookie.ToString().Should()
            .StartWith($"{SsoController.RefreshCookieName}=;");
    }

    /// <summary>Another site can post here, but cannot add the header without a preflight CORS refuses.</summary>
    [Fact]
    public async Task Logout_WithoutBearerHeader_LeavesTheRefreshCookie()
    {
        await _controller.Logout(CancellationToken.None);

        _controller.HttpContext.Response.Headers.SetCookie.Should().BeEmpty();
    }

    #endregion
}
