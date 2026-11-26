using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping and status codes of the survey progress and publishing endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyPublishControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyProgressService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyPublishController _controller;

    public SurveyPublishControllerTests()
    {
        _controller = new SurveyPublishController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("progress")]
    [InlineData("publish")]
    [InlineData("unpublish")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("progress")]
    [InlineData("publish")]
    [InlineData("unpublish")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Progress_Valid_Is200()
    {
        InScope();
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyProgressDto>.Success(new SurveyProgressDto()));

        (await CallAsync("progress")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Publish_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.PublishAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(5));

        (await CallAsync("publish")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Publish_Blocked_Is409()
    {
        InScope();
        _service.Setup(s => s.PublishAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Conflict("no questions"));

        (await CallAsync("publish")).Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Unpublish_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.UnpublishAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(5));

        (await CallAsync("unpublish")).Should().BeOfType<NoContentResult>();
    }

    private void InScope()
    {
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private async Task<IActionResult?> CallAsync(string action)
    {
        return action switch
        {
            "progress" => (await _controller.GetProgress(5, CancellationToken.None)).Result,
            "publish" => await _controller.Publish(5, CancellationToken.None),
            "unpublish" => await _controller.Unpublish(5, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
