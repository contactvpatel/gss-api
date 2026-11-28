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

/// <summary>Department scoping and status codes of the survey field rule endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyFieldRuleControllerTests
{
    private static readonly int[] Own = [30];
    private static readonly int[] Granted = [40];

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyFieldRuleService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyFieldRuleController _controller;

    public SurveyFieldRuleControllerTests()
    {
        _controller = new SurveyFieldRuleController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
    }

    [Theory]
    [InlineData("list")]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("list")]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task List_Valid_Is200()
    {
        InScope();
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyFieldRuleDto>>.Success([]));

        (await CallAsync("list")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Create_Valid_Is201PointingAtTheList()
    {
        InScope();
        _service.Setup(s => s.CreateAsync(5, It.IsAny<SaveSurveyFieldRuleDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyFieldRuleDto>.Success(new SurveyFieldRuleDto { SurveyFieldRuleId = 70 }));

        var result = await CallAsync("create");

        var created = result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.ActionName.Should().Be(nameof(SurveyFieldRuleController.GetRules));
        created.RouteValues!["id"].Should().Be(5);
    }

    [Fact]
    public async Task Create_InvalidRule_Is400()
    {
        InScope();
        _service.Setup(s => s.CreateAsync(5, It.IsAny<SaveSurveyFieldRuleDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyFieldRuleDto>.Failure("bad"));

        (await CallAsync("create")).Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Update_PassesBothIds_AndIs204()
    {
        InScope();
        _service.Setup(s => s.UpdateAsync(5, 70, It.IsAny<SaveSurveyFieldRuleDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Success(70));

        (await CallAsync("update")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Update_UnknownRule_Is404()
    {
        InScope();
        _service.Setup(s => s.UpdateAsync(5, 70, It.IsAny<SaveSurveyFieldRuleDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.NotFound());

        (await CallAsync("update")).Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.DeleteAsync(5, 70, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(70));

        (await CallAsync("delete")).Should().BeOfType<NoContentResult>();
    }

    [Theory]
    [InlineData("enable", true)]
    [InlineData("disable", false)]
    public async Task EnableAndDisable_PassBothIdsAndTheState_AndAre204(string action, bool active)
    {
        InScope();
        _service.Setup(s => s.SetActiveAsync(5, 70, active, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(70));

        (await CallAsync(action)).Should().BeOfType<NoContentResult>();
        _service.Verify(s => s.SetActiveAsync(5, 70, active, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("enable")]
    [InlineData("disable")]
    public async Task EnableAndDisable_UnknownRule_Are404(string action)
    {
        InScope();
        _service.Setup(s => s.SetActiveAsync(5, 70, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.NotFound());

        (await CallAsync(action)).Should().BeOfType<NotFoundObjectResult>();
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
            "list" => (await _controller.GetRules(5, CancellationToken.None)).Result,
            "create" => (await _controller.CreateRule(5, new SaveSurveyFieldRuleDto(), CancellationToken.None)).Result,
            "update" => await _controller.UpdateRule(5, 70, new SaveSurveyFieldRuleDto(), CancellationToken.None),
            "delete" => await _controller.DeleteRule(5, 70, CancellationToken.None),
            "enable" => await _controller.EnableRule(5, 70, CancellationToken.None),
            "disable" => await _controller.DisableRule(5, 70, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
