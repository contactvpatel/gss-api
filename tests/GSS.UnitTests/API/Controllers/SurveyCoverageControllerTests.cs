using System.Reflection;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Filters;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping and status codes of the survey coverage endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyCoverageControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyCoverageService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyCoverageController _controller;

    public SurveyCoverageControllerTests()
    {
        _controller = new SurveyCoverageController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("get")]
    [InlineData("options")]
    [InlineData("post")]
    [InlineData("delete")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("get")]
    [InlineData("options")]
    [InlineData("post")]
    [InlineData("delete")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EveryAction_Valid_Succeeds()
    {
        InScope();
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyCoverageDto>.Success(new SurveyCoverageDto()));
        _service.Setup(s => s.GetOptionsAsync(5, It.IsAny<SurveyCoverageSelectionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyCoverageOptionsDto>.Success(new SurveyCoverageOptionsDto()));
        _service.Setup(s => s.AddAsync(5, It.IsAny<SurveyCoverageSelectionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyCoverageAddedDto>.Success(new SurveyCoverageAddedDto { Added = 1 }));
        _service.Setup(s => s.DeleteAsync(5, 7, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(7));

        (await CallAsync("get")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("options")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("post")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("delete")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Failures_Are400_And_Conflicts409()
    {
        InScope();
        _service.Setup(s => s.AddAsync(5, It.IsAny<SurveyCoverageSelectionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyCoverageAddedDto>.Failure("no"));
        _service.Setup(s => s.GetOptionsAsync(5, It.IsAny<SurveyCoverageSelectionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyCoverageOptionsDto>.Conflict("no"));
        _service.Setup(s => s.DeleteAsync(5, 7, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Conflict("no"));

        (await CallAsync("post")).Should().BeOfType<BadRequestObjectResult>();
        (await CallAsync("options")).Should().BeOfType<ConflictObjectResult>();
        (await CallAsync("delete")).Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Delete_UnknownRow_Is404NamingTheRow()
    {
        InScope();
        _service.Setup(s => s.DeleteAsync(5, 7, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.NotFound());

        var result = await CallAsync("delete");

        result.Should().BeOfType<NotFoundObjectResult>().Which.Value
            .Should().BeOfType<Response<object>>().Which.Message.Should().Be("Coverage row not found");
    }

    [Fact]
    public void GetOptions_TakesTheSelectionInTheBody_AndNeedsView()
    {
        var action = typeof(SurveyCoverageController).GetMethod(nameof(SurveyCoverageController.GetOptions))!;

        // Hundreds of picks do not fit a URL, so the selection is posted.
        action.GetCustomAttribute<HttpPostAttribute>()!.Template.Should().Be("options");
        action.GetParameters().Single(p => p.Name == "selection")
            .GetCustomAttribute<FromBodyAttribute>().Should().NotBeNull();
        action.GetCustomAttribute<AsmAuthorizeAttribute>()!.GetRequirements().OfType<AsmPermissionRequirement>().Single().AnyOf
            .Should().Equal(new AsmPermission(ModuleCode.Surveys, AccessType.View));
        action.GetCustomAttribute<IdempotentAttribute>().Should().BeNull("the action calls MIS and writes nothing");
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
            "get" => (await _controller.GetCoverage(5, CancellationToken.None)).Result,
            "options" => (await _controller.GetOptions(5, new SurveyCoverageSelectionDto(), CancellationToken.None)).Result,
            "post" => (await _controller.AddCoverage(5, new SurveyCoverageSelectionDto(), CancellationToken.None)).Result,
            "delete" => await _controller.DeleteCoverage(5, 7, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
