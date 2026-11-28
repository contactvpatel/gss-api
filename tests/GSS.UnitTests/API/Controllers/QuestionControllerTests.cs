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

/// <summary>Department scoping and result mapping of the question endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class QuestionControllerTests
{
    private static readonly int[] Own = [30, 31];
    private static readonly int[] Granted = [40];
    private static readonly int[] Departments = [30, 31, 40];

    private readonly Mock<IQuestionService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly QuestionController _controller;

    public QuestionControllerTests()
    {
        _controller = new QuestionController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
        _service.Setup(s => s.IsInDepartmentsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Fact]
    public async Task GetAll_ScopesToTheCallersDepartments()
    {
        IReadOnlyList<QuestionDto> rows = [new() { QuestionId = 1, DepartmentId = 30, Name = "n" }];
        _service.Setup(s => s.GetByDepartmentsAsync(Departments, It.IsAny<CancellationToken>())).ReturnsAsync(rows);

        var result = await _controller.GetAll(CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<IReadOnlyList<QuestionDto>>>().Which.Data.Should().BeSameAs(rows);
    }

    [Fact]
    public async Task GetSurveys_ScopesTheNamesToTheCallersDepartments()
    {
        UsingSurveysDto usage = new() { OtherSurveyCount = 2 };
        _service.Setup(s => s.GetSurveysAsync(7, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(usage);

        var result = await _controller.GetSurveys(7, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<UsingSurveysDto>>().Which.Data.Should().BeSameAs(usage);
    }

    [Fact]
    public async Task GetSurveys_OfAQuestionNotTheCallers_Is404()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(7, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.GetSurveys(7, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetSurveysAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAll_InvalidCaller_Is403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await _controller.GetAll(CancellationToken.None);

        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.Verify(s => s.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetById_OtherDepartment_Is404()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(9, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.GetById(9, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_DepartmentNotTheCallers_Is404WithoutCreating()
    {
        var result = await _controller.Create(new CreateQuestionDto { Name = "n", QuestionTypeId = 1, DepartmentId = 99 }, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.CreateWithOptionsAsync(It.IsAny<CreateQuestionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>A department ASM shares with the caller is as good as an own one: the module permission decides what is allowed.</summary>
    [Fact]
    public async Task Create_InAGrantedDepartment_IsPassedToTheService()
    {
        _service.Setup(s => s.CreateWithOptionsAsync(It.IsAny<CreateQuestionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<QuestionDto>.Failure("rule"));

        await _controller.Create(new CreateQuestionDto { Name = "n", QuestionTypeId = 1, DepartmentId = 40 }, CancellationToken.None);

        _service.Verify(s => s.CreateWithOptionsAsync(It.IsAny<CreateQuestionDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_MovingToAnotherDepartment_Is404WithoutUpdating()
    {
        var result = await _controller.Update(1, new UpdateQuestionDto { DepartmentId = 99 }, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(
            s => s.UpdateWithOptionsAsync(It.IsAny<int>(), It.IsAny<UpdateQuestionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_InScope_FitsTheResponsesToTheType_AndIs204()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(1, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        UpdateQuestionDto request = new() { QuestionTypeId = 2 };
        _service.Setup(s => s.UpdateWithOptionsAsync(1, request, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<QuestionDto>.Success(new QuestionDto { QuestionId = 1 }));

        var result = await _controller.Update(1, request, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task GetTypes_ReturnsTheServiceTypes()
    {
        IReadOnlyList<QuestionTypeDto> types = [new() { CodeId = 46, Name = "Text Box" }];
        _service.Setup(s => s.GetQuestionTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(types);

        var result = await _controller.GetTypes(CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<IReadOnlyList<QuestionTypeDto>>>().Which.Data.Should().BeSameAs(types);
    }
}
