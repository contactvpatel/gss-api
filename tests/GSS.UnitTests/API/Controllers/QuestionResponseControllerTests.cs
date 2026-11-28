using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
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

/// <summary>Department scoping of the question-response endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class QuestionResponseControllerTests
{
    private static readonly int[] Own = [30];
    private static readonly int[] Granted = [40];

    private readonly Mock<IQuestionResponseService> _service = new();
    private readonly Mock<IQuestionService> _questions = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly QuestionResponseController _controller;

    public QuestionResponseControllerTests()
    {
        _controller = new QuestionResponseController(_service.Object, _questions.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
    }

    [Fact]
    public async Task GetAll_ScopesToTheCallersDepartments()
    {
        IReadOnlyList<QuestionResponseDto> rows = [new() { QuestionId = 5, ResponseIds = [1] }];
        _service.Setup(s => s.GetByDepartmentsAsync(new[] { 30, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(rows);

        var result = await _controller.GetAll(CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Update_QuestionOfAnotherDepartment_Is404WithoutCallingTheService()
    {
        _questions.Setup(q => q.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.Update(5, new UpdateQuestionResponseDto { ResponseIds = [1] }, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.UpdateAsync(It.IsAny<int>(), It.IsAny<UpdateQuestionResponseDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_Conflict_Is409()
    {
        _questions.Setup(q => q.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _service.Setup(s => s.CreateAsync(It.IsAny<CreateQuestionResponseDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<QuestionResponseDto>.Conflict("already"));

        var result = await _controller.Create(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [1] }, CancellationToken.None);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task GetSurveys_ScopesTheNamesToTheCallersDepartments()
    {
        UsingSurveysDto usage = new() { OtherSurveyCount = 2 };
        _questions.Setup(q => q.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _service.Setup(s => s.GetSurveysAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(usage);

        var result = await _controller.GetSurveys(5, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<UsingSurveysDto>>().Which.Data.Should().BeSameAs(usage);
    }

    [Fact]
    public async Task GetSurveys_OfAQuestionNotTheCallers_Is404()
    {
        var result = await _controller.GetSurveys(5, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetSurveysAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_InScope_Is204()
    {
        _questions.Setup(q => q.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _service.Setup(s => s.DeleteAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(5));

        var result = await _controller.Delete(5, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }
}
