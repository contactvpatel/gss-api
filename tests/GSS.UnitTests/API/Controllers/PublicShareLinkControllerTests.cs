using System.Reflection;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

[Trait("Category", TestCategories.Unit)]
public class PublicShareLinkControllerTests
{
    private readonly Mock<IShareLinkLaunchService> _service = new();
    private readonly PublicShareLinkController _controller;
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
}
