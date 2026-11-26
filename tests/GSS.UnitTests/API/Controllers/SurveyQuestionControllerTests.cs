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

/// <summary>Department scoping and status codes of the survey question endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyQuestionControllerTests
{
    private static readonly int[] Own = [30];
    private static readonly int[] Granted = [40];

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyQuestionController _controller;

    public SurveyQuestionControllerTests()
    {
        _controller = new SurveyQuestionController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
    }

    [Theory]
    [InlineData("available")]
    [InlineData("list")]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("layout")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("available")]
    [InlineData("list")]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("layout")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Add_Conflict_Is409()
    {
        InScope();
        _service.Setup(s => s.AddAsync(5, It.IsAny<AddSurveyQuestionsDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Conflict("already"));

        (await CallAsync("add")).Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Add_Valid_Is201()
    {
        InScope();
        IReadOnlyList<SurveyQuestionDto> added = [new() { SurveyTemplateId = 101 }];
        _service.Setup(s => s.AddAsync(5, It.IsAny<AddSurveyQuestionsDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success(added));

        var result = await CallAsync("add");

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status201Created);
    }

    [Fact]
    public async Task Update_PassesBothIds_AndIs204()
    {
        InScope();
        _service.Setup(s => s.UpdateAsync(5, 101, It.IsAny<UpdateSurveyQuestionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Success(101));

        (await CallAsync("update")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.DeleteAsync(5, 101, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(101));

        (await CallAsync("delete")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task SaveLayout_Conflict_Is409()
    {
        InScope();
        _service.Setup(s => s.SaveLayoutAsync(5, It.IsAny<SurveyLayoutDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Conflict("changed"));

        (await CallAsync("layout")).Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task SaveLayout_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.SaveLayoutAsync(5, It.IsAny<SurveyLayoutDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Success(5));

        (await CallAsync("layout")).Should().BeOfType<NoContentResult>();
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
            "available" => (await _controller.GetAvailableQuestions(5, CancellationToken.None)).Result,
            "list" => (await _controller.GetQuestions(5, CancellationToken.None)).Result,
            "add" => (await _controller.AddQuestions(5, new AddSurveyQuestionsDto { QuestionIds = [8] }, CancellationToken.None)).Result,
            "update" => await _controller.UpdateQuestion(5, 101, new UpdateSurveyQuestionDto(), CancellationToken.None),
            "delete" => await _controller.DeleteQuestion(5, 101, CancellationToken.None),
            "layout" => await _controller.SaveLayout(5, new SurveyLayoutDto(), CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
