using System.Reflection;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

[Trait("Category", TestCategories.Unit)]
public class PublicShareLinkControllerTests
{
    private readonly Mock<IShareLinkLaunchService> _service = new();
    private readonly PublicShareLinkController _controller;
    private static readonly Guid LaunchKey = Guid.Parse("3B0C1F4E-0D9B-4C5E-9F1A-2B3C4D5E6F71");
    private readonly string _token = ShareLinkTokens.Generate();

    public PublicShareLinkControllerTests()
    {
        _controller = new PublicShareLinkController(_service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public void Controller_IsAnonymous_AndGetInfoIsRateLimited()
    {
        var type = typeof(PublicShareLinkController);
        type.GetCustomAttribute<RouteAttribute>()!.Template.Should().Be("api/v{version:apiVersion}/share-links");
        type.GetCustomAttribute<AllowAnonymousAttribute>().Should().NotBeNull();
        type.GetCustomAttributes<AsmAuthorizeAttribute>(true).Should().BeEmpty();

        var getInfo = type.GetMethod("GetInfo")!;
        getInfo.GetCustomAttribute<HttpGetAttribute>()!.Template.Should().Be("{token:regex(^[[A-Za-z0-9_-]]{{22}}\\z)}");
        getInfo.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("share-link-open");
        PublicShareLinkController.OpenPolicy.Should().Be("share-link-open");
    }

    [Fact]
    public async Task GetInfo_Is200WithTheInfo()
    {
        var info = new ShareLinkInfoDto { SurveyName = "Event feedback", AccessMode = "Sso", State = ShareLinkStates.Open };
        _service.Setup(s => s.GetInfoAsync(_token, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ShareLinkInfoDto>.Success(info));

        var result = (await _controller.GetInfo(_token, CancellationToken.None)).Result;

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<Response<ShareLinkInfoDto>>()
            .Which.Data.Should().Be(info);
    }

    [Fact]
    public async Task GetInfo_Missing_Is404_WithoutTheTokenInTheMessage()
    {
        _service.Setup(s => s.GetInfoAsync(_token, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ShareLinkInfoDto>.NotFound());

        var result = (await _controller.GetInfo(_token, CancellationToken.None)).Result;

        var notFound = result.Should().BeOfType<NotFoundObjectResult>().Subject;
        System.Text.Json.JsonSerializer.Serialize(notFound.Value).Should().NotContain(_token);
    }

    private static MethodInfo Action(string name) => typeof(PublicShareLinkController).GetMethod(name)!;

    private static OpenPublicShareLinkDto Captcha() => new() { CaptchaToken = "captcha-token" };

    [Theory]
    [InlineData("GetInfo", typeof(HttpGetAttribute), "{token:regex(^[[A-Za-z0-9_-]]{{22}}\\z)}", "share-link-open")]
    [InlineData("OpenPublic", typeof(HttpPostAttribute), "{token:regex(^[[A-Za-z0-9_-]]{{22}}\\z)}/public-launches", "share-link-open")]
    [InlineData("GetPublicForm", typeof(HttpGetAttribute), "public-launches/{launchKey:guid}/form", "share-link-open")]
    [InlineData("SavePublicResponse", typeof(HttpPutAttribute), "public-launches/{launchKey:guid}/response", "share-link-save")]
    [InlineData("GetPublicAsset", typeof(HttpGetAttribute), "public-launches/{launchKey:guid}/assets/{assetId:int:min(1)}", "share-link-open")]
    public void Actions_HaveTheirRoutes_AndRateLimits(string name, Type verb, string template, string? policy)
    {
        ((HttpMethodAttribute)Action(name).GetCustomAttribute(verb)!).Template.Should().Be(template);
        Action(name).GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName.Should().Be(policy);
        if (policy is null)
        {
            Action(name).GetCustomAttribute<EnableRateLimitingAttribute>().Should().BeNull();
        }
    }

    /// <summary>Every public route is anonymous through the class; none asks for ASM, caller headers or an idempotency key.</summary>
    [Fact]
    public void PublicRoutes_AreAnonymous_WithNoAsmCallerHeadersOrIdempotency()
    {
        foreach (var method in typeof(PublicShareLinkController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            method.GetCustomAttributes<AsmAuthorizeAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<RequiresCallerHeadersAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<IdempotentAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<AuthorizeAttribute>().Should().BeEmpty(method.Name);
        }
    }

    [Fact]
    public void OpenPublic_DocumentsItsOutcomes()
    {
        Action("OpenPublic").GetCustomAttributes<ProducesResponseTypeAttribute>().Select(a => a.StatusCode)
            .Should().BeEquivalentTo([200, 400, 404, 409, 503]);
    }

    [Fact]
    public async Task OpenPublic_PassesTheCaptchaToken_AndTheClientIp_And200()
    {
        _controller.HttpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("::ffff:203.0.113.7");
        var launch = new ShareLinkLaunchDto { LaunchKey = LaunchKey, ExpiresAt = DateTime.UtcNow };
        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", "203.0.113.7", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.Success(launch));

        var result = (await _controller.OpenPublic(_token, Captcha(), CancellationToken.None)).Result;

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<Response<ShareLinkLaunchDto>>()
            .Which.Data.Should().Be(launch);
    }

    [Fact]
    public async Task OpenPublic_WithoutARemoteAddress_PassesNoIp()
    {
        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.NotFound());

        (await _controller.OpenPublic(_token, Captcha(), CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OpenPublic_Maps400_404_And409_WithoutTheTokenInTheMessage()
    {
        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.Failure("The CAPTCHA could not be verified. Please try again."));
        (await _controller.OpenPublic(_token, Captcha(), CancellationToken.None)).Result.Should().BeOfType<BadRequestObjectResult>();

        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.Conflict("This link is closed."));
        (await _controller.OpenPublic(_token, Captcha(), CancellationToken.None)).Result.Should().BeOfType<ConflictObjectResult>();

        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.NotFound());
        var notFound = (await _controller.OpenPublic(_token, Captcha(), CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>().Subject;
        System.Text.Json.JsonSerializer.Serialize(notFound.Value).Should().NotContain(_token);
    }

    /// <summary>An outage is the exception handler's 503, never a result the controller maps.</summary>
    [Fact]
    public async Task OpenPublic_CaptchaOutage_Propagates()
    {
        _service.Setup(s => s.OpenPublicAsync(_token, "captcha-token", null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("Captcha", ExternalServiceFailure.Unavailable, "down"));

        Func<Task> act = () => _controller.OpenPublic(_token, Captcha(), CancellationToken.None);

        await act.Should().ThrowAsync<ExternalServiceException>();
    }

    [Fact]
    public async Task PublicLaunchRoutes_CallThePublicService_AndMapItsResults()
    {
        var body = new SaveSurveyLaunchResponseDto();
        _service.Setup(s => s.GetPublicFormAsync(LaunchKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto { LaunchId = LaunchKey }));
        _service.Setup(s => s.SavePublicResponseAsync(LaunchKey, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.Conflict("Already submitted."));
        _service.Setup(s => s.GetPublicAssetAsync(LaunchKey, 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.NotFound());

        (await _controller.GetPublicForm(LaunchKey, CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        (await _controller.SavePublicResponse(LaunchKey, body, CancellationToken.None)).Result.Should().BeOfType<ConflictObjectResult>();
        (await _controller.GetPublicAsset(LaunchKey, 3, CancellationToken.None)).Should().BeOfType<NotFoundObjectResult>();

        _service.Setup(s => s.SavePublicResponseAsync(LaunchKey, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.Failure("Question 1 is not in this survey."));
        (await _controller.SavePublicResponse(LaunchKey, body, CancellationToken.None)).Result.Should().BeOfType<BadRequestObjectResult>();

        _service.Setup(s => s.SavePublicResponseAsync(LaunchKey, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.NotFound());
        (await _controller.SavePublicResponse(LaunchKey, body, CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
    }
}
