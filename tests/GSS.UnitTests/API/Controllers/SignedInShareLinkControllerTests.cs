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
using GSS.Core.Interfaces.Base;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Constraints;
using Microsoft.AspNetCore.Routing.Patterns;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

[Trait("Category", TestCategories.Unit)]
public class SignedInShareLinkControllerTests
{
    private const int PersonId = 900;
    private static readonly Guid LaunchKey = Guid.Parse("3B0C1F4E-0D9B-4C5E-9F1A-2B3C4D5E6F70");

    private readonly Mock<IShareLinkLaunchService> _service = new();
    private readonly Mock<IUserContext> _user = new();
    private readonly SignedInShareLinkController _controller;
    private readonly string _token = ShareLinkTokens.Generate();

    public SignedInShareLinkControllerTests()
    {
        _user.Setup(u => u.GetUserId()).Returns(PersonId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _controller = new SignedInShareLinkController(_service.Object, _user.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    private static MethodInfo Action(string name) => typeof(SignedInShareLinkController).GetMethod(name)!;

    private static IEnumerable<MethodInfo> Actions() =>
        typeof(SignedInShareLinkController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);

    [Fact]
    public void Controller_NeedsSignInOnly_NoAnonymousNoAsmNoCallerHeaders()
    {
        var type = typeof(SignedInShareLinkController);
        type.GetCustomAttribute<RouteAttribute>()!.Template.Should().Be("api/v{version:apiVersion}/share-links");
        type.BaseType.Should().Be(typeof(ApiControllerBase));
        type.GetCustomAttributes<AllowAnonymousAttribute>(true).Should().BeEmpty();
        type.GetCustomAttributes<AsmAuthorizeAttribute>(true).Should().BeEmpty();
        type.GetCustomAttributes<RequiresCallerHeadersAttribute>(true).Should().BeEmpty();
        foreach (var method in Actions())
        {
            method.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<AsmAuthorizeAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<RequiresCallerHeadersAttribute>().Should().BeEmpty(method.Name);
            method.GetCustomAttributes<IdempotentAttribute>().Should().BeEmpty(method.Name);
        }
    }

    [Theory]
    [InlineData("Open", typeof(HttpPostAttribute), "{token:regex(^[[A-Za-z0-9_-]]{{22}}\\z)}/launches")]
    [InlineData("GetForm", typeof(HttpGetAttribute), "launches/{launchKey:guid}/form")]
    [InlineData("SaveResponse", typeof(HttpPutAttribute), "launches/{launchKey:guid}/response")]
    [InlineData("GetAsset", typeof(HttpGetAttribute), "launches/{launchKey:guid}/assets/{assetId:int:min(1)}")]
    public void Actions_HaveTheirRoutes(string name, Type verb, string template)
    {
        ((HttpMethodAttribute)Action(name).GetCustomAttribute(verb)!).Template.Should().Be(template);
    }

    [Theory]
    [InlineData("Open", "share-link-open")]
    [InlineData("GetForm", "share-link-open")]
    [InlineData("GetAsset", "share-link-open")]
    [InlineData("SaveResponse", "share-link-save")]
    public void EveryAction_IsRateLimited(string name, string policy)
    {
        Action(name).GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(policy);
    }

    [Theory]
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW7t", true)]
    [InlineData("AAAAAAAAAAAAAAAAAAAA-_", true)]
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW7", false)] // 21
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW7tt", false)] // 23
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW+/", false)]
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW7=", false)]
    [InlineData("launches", false)]
    [InlineData("q3Vx9yQm1b0r8Z2kD4nW7t\n", false)] // $ would match before a trailing newline
    public void TokenRoute_AcceptsOnly22Base64UrlCharacters(string token, bool matches)
    {
        // As MVC reads an attribute route: [[ ]] tokens first, then {{ }} by the route parser.
        string template = AttributeRouteModel.ReplaceTokens(
            ((HttpMethodAttribute)Action("Open").GetCustomAttribute(typeof(HttpPostAttribute))!).Template!,
            new Dictionary<string, string?>())!;
        var parameter = RoutePatternFactory.Parse(template).GetParameter("token")!;
        string policy = parameter.ParameterPolicies.Single().Content!;
        policy.Should().Be(@"regex(^[A-Za-z0-9_-]{22}\z)");
        var constraint = new RegexRouteConstraint(policy["regex(".Length..^1]);

        constraint.Match(null, null, "token", new RouteValueDictionary { ["token"] = token }, RouteDirection.IncomingRequest)
            .Should().Be(matches);
    }

    [Fact]
    public void OnlySave_HasTheSaveRateLimit()
    {
        Action("SaveResponse").GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("share-link-save");
        PublicShareLinkController.SavePolicy.Should().Be("share-link-save");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    public async Task EveryAction_WithoutANumericPerson_Is401WithoutCallingTheService(string? userId)
    {
        _user.Setup(u => u.GetUserId()).Returns(userId);

        (await _controller.Open(_token, CancellationToken.None)).Result.Should().BeOfType<UnauthorizedObjectResult>();
        (await _controller.GetForm(LaunchKey, CancellationToken.None)).Result.Should().BeOfType<UnauthorizedObjectResult>();
        (await _controller.SaveResponse(LaunchKey, new SaveSurveyLaunchResponseDto(), CancellationToken.None)).Result
            .Should().BeOfType<UnauthorizedObjectResult>();
        (await _controller.GetAsset(LaunchKey, 3, CancellationToken.None)).Should().BeOfType<UnauthorizedObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Open_PassesTheSignedInPerson_And200()
    {
        var launch = new ShareLinkLaunchDto { LaunchKey = LaunchKey, ExpiresAt = DateTime.UtcNow, HasResponse = true };
        _service.Setup(s => s.OpenSignedInAsync(_token, PersonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.Success(launch));

        var result = (await _controller.Open(_token, CancellationToken.None)).Result;

        result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<Response<ShareLinkLaunchDto>>()
            .Which.Data.Should().Be(launch);
    }

    [Fact]
    public async Task Open_Maps404And409_WithoutTheTokenInTheMessage()
    {
        _service.Setup(s => s.OpenSignedInAsync(_token, PersonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.NotFound());
        var notFound = (await _controller.Open(_token, CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>().Subject;
        System.Text.Json.JsonSerializer.Serialize(notFound.Value).Should().NotContain(_token);

        _service.Setup(s => s.OpenSignedInAsync(_token, PersonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ShareLinkLaunchDto>.Conflict("This link is closed."));
        (await _controller.Open(_token, CancellationToken.None)).Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task LaunchRoutes_PassTheSignedInPerson()
    {
        var body = new SaveSurveyLaunchResponseDto();
        _service.Setup(s => s.GetSignedInFormAsync(LaunchKey, PersonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto { LaunchId = LaunchKey }));
        _service.Setup(s => s.SaveSignedInResponseAsync(LaunchKey, PersonId, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.Conflict("Unpublished."));
        _service.Setup(s => s.GetSignedInAssetAsync(LaunchKey, PersonId, 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.NotFound());

        (await _controller.GetForm(LaunchKey, CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        (await _controller.SaveResponse(LaunchKey, body, CancellationToken.None)).Result.Should().BeOfType<ConflictObjectResult>();
        (await _controller.GetAsset(LaunchKey, 3, CancellationToken.None)).Should().BeOfType<NotFoundObjectResult>();
    }
}
