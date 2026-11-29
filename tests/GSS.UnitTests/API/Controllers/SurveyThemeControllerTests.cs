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

/// <summary>Department scoping and status codes of the theme writes.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyThemeControllerTests
{
    private static readonly int[] Departments = [30, 40];

    private readonly Mock<ISurveyThemeService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyThemeController _controller;

    public SurveyThemeControllerTests()
    {
        _controller = new SurveyThemeController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("getById")]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action, new SaveSurveyThemeDto { DepartmentId = 30 });

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetById_IsScopedToTheCallersDepartments()
    {
        _service.Setup(s => s.GetAsync(9, Departments, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyThemeDto>.Success(new SurveyThemeDto { SurveyThemeId = 9 }));
        _service.Setup(s => s.GetAsync(12, Departments, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyThemeDto>.NotFound());

        (await _controller.GetById(9, CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        (await _controller.GetById(12, CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Create_WithoutDepartment_Is400_AndOutsideTheScope_Is404_WithoutCallingTheService()
    {
        (await CallAsync("create", new SaveSurveyThemeDto())).Should().BeOfType<BadRequestObjectResult>();
        (await CallAsync("create", new SaveSurveyThemeDto { DepartmentId = 31 })).Should().BeOfType<NotFoundObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("success", typeof(CreatedAtActionResult))]
    [InlineData("failure", typeof(BadRequestObjectResult))]
    [InlineData("conflict", typeof(ConflictObjectResult))]
    public async Task Create_MapsTheOutcome(string outcome, Type expected)
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<SaveSurveyThemeDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(outcome switch
            {
                "success" => Result<SurveyThemeDto>.Success(new SurveyThemeDto { SurveyThemeId = 20 }),
                "failure" => Result<SurveyThemeDto>.Failure("Image 3 does not exist in the department."),
                _ => Result<SurveyThemeDto>.Conflict("The department already has a theme named 'x'.")
            });

        (await CallAsync("create", new SaveSurveyThemeDto { DepartmentId = 40 })).Should().BeOfType(expected);
    }

    [Theory]
    [InlineData("update", "success", typeof(NoContentResult))]
    [InlineData("update", "conflict", typeof(ConflictObjectResult))]
    [InlineData("update", "notFound", typeof(NotFoundObjectResult))]
    [InlineData("delete", "success", typeof(NoContentResult))]
    [InlineData("delete", "conflict", typeof(ConflictObjectResult))]
    [InlineData("delete", "notFound", typeof(NotFoundObjectResult))]
    public async Task UpdateAndDelete_PassTheScope_AndMapTheOutcome(string action, string outcome, Type expected)
    {
        var result = outcome switch
        {
            "success" => Result<int>.Success(9),
            "conflict" => Result<int>.Conflict("GSS themes can't be changed."),
            _ => Result<int>.NotFound()
        };
        _service.Setup(s => s.UpdateAsync(9, It.IsAny<SaveSurveyThemeDto>(), Departments, It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);
        _service.Setup(s => s.DeleteAsync(9, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(result);

        (await CallAsync(action, new SaveSurveyThemeDto())).Should().BeOfType(expected);
    }

    private async Task<IActionResult> CallAsync(string action, SaveSurveyThemeDto dto)
    {
        return action switch
        {
            "getById" => (await _controller.GetById(9, CancellationToken.None)).Result!,
            "create" => (await _controller.Create(dto, CancellationToken.None)).Result!,
            "update" => await _controller.Update(9, dto, CancellationToken.None),
            _ => await _controller.Delete(9, CancellationToken.None)
        };
    }
}
