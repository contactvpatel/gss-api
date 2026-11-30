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

/// <summary>Department scoping and status codes of the survey design and theme endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyDesignControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyDesignService> _service = new();
    private readonly Mock<ISurveyThemeService> _themes = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyDesignController _controller;
    private readonly SurveyThemeController _themeController;

    public SurveyDesignControllerTests()
    {
        _controller = new SurveyDesignController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _themeController = new SurveyThemeController(_themes.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("get")]
    [InlineData("put")]
    [InlineData("versions")]
    [InlineData("version")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("get")]
    [InlineData("put")]
    [InlineData("versions")]
    [InlineData("version")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        NoScope();

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Get_Valid_Is200()
    {
        InScope();
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDesignDto>.Success(new SurveyDesignDto()));

        (await CallAsync("get")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Versions_Valid_Are200()
    {
        InScope();
        _service.Setup(s => s.ListVersionsAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyDesignVersionSummaryDto>>.Success([]));
        _service.Setup(s => s.GetVersionAsync(5, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDesignVersionDto>.Success(new SurveyDesignVersionDto()));

        (await CallAsync("versions")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("version")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Version_NotFound_Is404()
    {
        InScope();
        _service.Setup(s => s.GetVersionAsync(5, 9, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDesignVersionDto>.NotFound());

        (await CallAsync("version")).Should().BeOfType<NotFoundObjectResult>();
    }

    [Theory]
    [InlineData("success", typeof(NoContentResult))]
    [InlineData("failure", typeof(BadRequestObjectResult))]
    [InlineData("conflict", typeof(ConflictObjectResult))]
    [InlineData("notFound", typeof(NotFoundObjectResult))]
    public async Task Put_MapsTheOutcome(string outcome, Type expected)
    {
        InScope();
        _service.Setup(s => s.SaveAsync(5, It.IsAny<SaveSurveyDesignDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome switch
            {
                "success" => Result<int>.Success(5),
                "failure" => Result<int>.Failure("Theme 77 does not exist."),
                "conflict" => Result<int>.Conflict("The theme locks these settings: color.primary."),
                _ => Result<int>.NotFound()
            });

        (await CallAsync("put")).Should().BeOfType(expected);
    }

    [Fact]
    public async Task Themes_AreThoseOfTheCallersDepartments()
    {
        _themes.Setup(s => s.GetAvailableAsync(new[] { 30, 40 }, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveyThemeDto { Name = "GSS default" }]);

        var result = await _themeController.GetAll(CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Themes_WithoutAScope_Is403()
    {
        NoScope();

        var result = await _themeController.GetAll(CancellationToken.None);

        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _themes.VerifyNoOtherCalls();
    }

    private void InScope()
    {
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private void NoScope()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);
    }

    private async Task<IActionResult> CallAsync(string action)
    {
        return action switch
        {
            "get" => (await _controller.GetDesign(5, CancellationToken.None)).Result!,
            "versions" => (await _controller.ListDesignVersions(5, CancellationToken.None)).Result!,
            "version" => (await _controller.GetDesignVersion(5, 9, CancellationToken.None)).Result!,
            _ => await _controller.SaveDesign(5, new SaveSurveyDesignDto(), CancellationToken.None)
        };
    }
}
