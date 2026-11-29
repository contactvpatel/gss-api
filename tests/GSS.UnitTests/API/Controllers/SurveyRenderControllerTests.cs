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

/// <summary>Department scoping and status codes of the render endpoint.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyRenderControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyRenderService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyRenderController _controller;

    public SurveyRenderControllerTests()
    {
        _controller = new SurveyRenderController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Fact]
    public async Task SurveyOfAnotherDepartment_Is404WithoutCallingTheService()
    {
        (await _controller.GetRender(5, CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WithoutAScope_Is403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        (await _controller.GetRender(5, CancellationToken.None)).Result
            .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task SurveyInScope_Is200()
    {
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyRenderDto>.Success(new SurveyRenderDto { SurveyId = 5 }));

        (await _controller.GetRender(5, CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
    }
}
